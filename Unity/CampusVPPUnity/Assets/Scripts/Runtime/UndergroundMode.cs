// UndergroundMode.cs
// 地下电缆模式：Godot underground_cables.gd + cable_map.gd 的 Unity 移植（运行时脚本）。
// 5 条逻辑线路（光伏/储能/电网/配电出线/充电桩），电缆走敞口混凝土管沟，埋深 DUCT_Y = -4m；
// 接头井（地下）+ 检修井盖/标识桩（地面）；地下变电室在配电房东侧。
// 位置一律按 Godot (x,y,z) -> Unity (x,y,-z) 转录。
// 走向小图：单独 Canvas 上的 RawImage，Texture2D 程序化绘制俯视走向 + 图例
//（cable_map.gd 画法：世界 x∈[-170,170]、z∈[-150,90] 映射到 280x150 图区）。

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CampusVPP
{
    public class UndergroundMode : MonoBehaviour
    {
        public const float DuctY = -4.0f;
        const float CableRadius = 1.3f;

        // ---- 线路（Godot LINES，颜色/标题/路径原样，z 取反）----
        // 0 光伏 #d97706、1 储能 #059669、2 电网 #0284c7、3 配电房 #38bdf8、4 充电桩 #ea580c
        static readonly Color[] LineColors =
        {
            new Color(0.85f, 0.47f, 0.02f), // #d97706
            new Color(0.02f, 0.59f, 0.41f), // #059669
            new Color(0.01f, 0.52f, 0.78f), // #0284c7
            new Color(0.22f, 0.74f, 0.97f), // #38bdf8
            new Color(0.92f, 0.35f, 0.05f), // #ea580c
        };

        public static readonly string[] LineShort = { "光伏", "储能", "电网", "配电房", "充电桩" };

        static readonly string[] LineTitles =
        {
            "地下电缆 1：屋顶光伏 → 配电房 / 储能（橙色）",
            "地下电缆 2：储能柜 ⇄ 配电房（绿色）",
            "地下电缆 3：外部电网 → 变压器（深蓝）",
            "地下电缆 4：配电房 → 各教学楼（浅蓝）",
            "地下电缆 5：配电房 → 停车场充电桩 / V2G（橙红）",
        };

        // 每条线路的物理路径（Godot z 取反；y=0，实际铺设在 DuctY）。
        // 注意：Godot 是 Catmull-Rom 曲线 1m 一步采样；此处路径全是轴对齐折线，
        // 故用直线分段 1m 采样代替（拐角无圆弧，见汇报简化点）。
        static readonly Vector3[][][] LinePaths =
        {
            // 0 光伏
            new[]
            {
                new[] { V(-14f, 85.5f), V(-14f, 60f), V(31.5f, 60f), V(31.5f, -44f), V(120f, -44f), V(120f, -39f) },
                new[] { V(-14f, 44f), V(-14f, 60f) },
                new[] { V(80f, 23.5f), V(80f, 60f), V(31.5f, 60f) },
            },
            // 1 储能
            new[]
            {
                new[] { V(110f, -41f), V(118f, -41f) },
            },
            // 2 电网
            new[]
            {
                new[] { V(-160f, 140f), V(160f, 140f), V(160f, -38f), V(140f, -38f) },
            },
            // 3 配电房
            new[]
            {
                new[] { V(118f, -39f), V(35f, -39f), V(35f, 14f), V(-14f, 14f) },
                new[] { V(-14f, 14f), V(-14f, 27f) },
                new[] { V(-14f, 14f), V(-14f, 1f) },
            },
            // 4 充电桩
            new[]
            {
                new[] { V(118f, -47f), V(46f, -47f), V(46f, -76f) },
            },
        };

        static Vector3 V(float x, float zUnity)
        {
            return new Vector3(x, 0f, zUnity);
        }

        // 接头井（Godot WELLS，pos 为 (x, zGodot) -> Unity (x, -zGodot)）。
        struct Well
        {
            public Vector3 Pos;
            public int Line;
            public string Label;
            public Well(float x, float zUnity, int line, string label)
            {
                Pos = new Vector3(x, 0f, zUnity); Line = line; Label = label;
            }
        }

        static readonly Well[] Wells =
        {
            new Well(-14f, 60f, 0, "光伏汇线井"),
            new Well(31.5f, 60f, 0, ""),
            new Well(80f, 60f, 0, ""),
            new Well(114f, -41f, 1, "储能接线井"),
            new Well(-122f, 140f, 2, "进线井"),
            new Well(160f, 140f, 2, ""),
            new Well(160f, -38f, 2, ""),
            new Well(35f, -39f, 3, ""),
            new Well(35f, 14f, 3, ""),
            new Well(-14f, 14f, 3, ""),
            new Well(46f, -47f, 4, "充电线井"),
            new Well(46f, -60f, 4, ""),
        };

        // 地下变电室：Godot (143, 0, 38) -> Unity (143, 0, -38)，20x16。
        public static readonly Vector3 BasementPos = new Vector3(143f, 0f, -38f);
        public static readonly Vector2 BasementSize = new Vector2(20f, 16f);

        // 走向小图端点短名（cable_map.gd ends，只标分散的三处）。
        static readonly Vector3[] MapEndPoints =
        {
            new Vector3(-14f, 0f, 85.5f),   // 光伏
            new Vector3(-160f, 0f, 140f),   // 电网
            new Vector3(46f, 0f, -76f),     // 充电桩
        };
        static readonly string[] MapEndNames = { "光伏", "电网", "充电桩" };
        // 主线中段标签偏移（cable_map.gd _label_off，y 向下为正）。
        static readonly Vector2[] MapLabelOff =
        {
            new Vector2(0f, 0f), new Vector2(-8f, -20f), new Vector2(0f, 0f),
            new Vector2(-48f, -4f), new Vector2(14f, 12f),
        };

        GameObject _underGroup, _manholeGroup;
        Canvas _mapCanvas;
        RawImage _mapImage;
        Texture2D _mapTex;
        Text _mapTitle;
        readonly List<Text> _mapLineLabels = new List<Text>();
        readonly List<Text> _mapEndLabels = new List<Text>();

        // 流光点：每条物理路径 3 颗。
        class FlowPath
        {
            public int Line;
            public bool Main;
            public List<Vector3> Samples;
            public List<Transform> Dots;
            public float U;
        }
        readonly List<FlowPath> _flowPaths = new List<FlowPath>();
        bool _isOn;
        public bool Island = false;

        public bool IsOn
        {
            get { return _isOn; }
        }

        public void Setup()
        {
            _underGroup = new GameObject("Underground");
            _underGroup.transform.SetParent(transform, false);
            _manholeGroup = new GameObject("Manholes");
            _manholeGroup.transform.SetParent(transform, false);
            BuildSoil();
            for (int li = 0; li < LinePaths.Length; li++)
            {
                for (int pi = 0; pi < LinePaths[li].Length; pi++)
                {
                    Vector3[] pts = LinePaths[li][pi];
                    BuildTrench(pts);
                    var samples = SamplePath(pts);
                    BuildTube(samples, LineColors[li]);
                    var fp = new FlowPath
                    {
                        Line = li,
                        Main = pi == 0,
                        Samples = samples,
                        Dots = new List<Transform>(),
                        U = 0f,
                    };
                    for (int d = 0; d < 3; d++)
                    {
                        var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                        dot.name = "FlowDot";
                        dot.transform.SetParent(_underGroup.transform, false);
                        dot.transform.localScale = Vector3.one * 3f; // DOT_R 1.5 -> 直径 3
                        dot.GetComponent<MeshRenderer>().sharedMaterial = UnlitWhite();
                        dot.SetActive(false);
                        fp.Dots.Add(dot.transform);
                    }
                    _flowPaths.Add(fp);
                }
            }
            foreach (var w in Wells) BuildWell(w);
            BuildBasement();
            BuildLights();
            BuildCableMap();
            SetVisible(false);
        }

        public void SetVisible(bool on)
        {
            _isOn = on;
            if (_underGroup != null) _underGroup.SetActive(on);
            if (_manholeGroup != null) _manholeGroup.SetActive(!on);
            if (_mapCanvas != null) _mapCanvas.gameObject.SetActive(on);
        }

        public void Toggle()
        {
            SetVisible(!_isOn);
        }

        // ================= 材质 =================

        static Material Lit(string hex, float smooth = 0.85f, float metal = 0f)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            Color c;
            ColorUtility.TryParseHtmlString(hex, out c);
            m.color = c;
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", metal);
            return m;
        }

        static Material Unlit(Color c)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            m.color = c;
            return m;
        }

        static Material _unlitWhite;
        static Material UnlitWhite()
        {
            if (_unlitWhite == null) _unlitWhite = Unlit(Color.white);
            return _unlitWhite;
        }

        static Material GlowMat(Color c, float energy)
        {
            var m = Lit("#ffffff", 0.4f, 0f);
            m.color = c;
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * energy);
            return m;
        }

        // ================= 几何 =================

        static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static GameObject Cyl(Transform parent, string name, Vector3 pos, float radius, float height, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = new Vector3(radius, height * 0.5f, radius);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        void BuildSoil()
        {
            // 土层底板：只在电缆网下方铺深色土层（Godot _build_soil，z 取反）。
            Box(_underGroup.transform, "SoilDeep", new Vector3(6f, -10.6f, -9f),
                new Vector3(520f, 0.5f, 460f), Lit("#14100c", 1f, 0f));
            Box(_underGroup.transform, "Soil", new Vector3(6f, -9.8f, -9f),
                new Vector3(252f, 0.5f, 212f), Lit("#33291f", 1f, 0f));
        }

        void BuildTrench(Vector3[] pts)
        {
            // 敞口混凝土管沟：底板 + 两侧壁（无盖板），Godot _build_trench。
            var mat = Lit("#c3ced6", 0.85f, 0f);
            for (int i = 0; i < pts.Length - 1; i++)
            {
                Vector3 a = pts[i], b = pts[i + 1];
                float dx = b.x - a.x, dz = b.z - a.z;
                float len = Mathf.Sqrt(dx * dx + dz * dz);
                if (len < 0.5f) continue;
                var seg = new GameObject("TrenchSeg");
                seg.transform.SetParent(_underGroup.transform, false);
                seg.transform.position = new Vector3((a.x + b.x) / 2f, 0f, (a.z + b.z) / 2f);
                seg.transform.rotation = Quaternion.Euler(0f, Mathf.Atan2(dx, dz) * Mathf.Rad2Deg, 0f);
                Box(seg.transform, "TrenchFloor", new Vector3(0f, DuctY - 1.55f, 0f),
                    new Vector3(4.6f, 0.5f, len + 1.4f), mat);
                Box(seg.transform, "TrenchWallL", new Vector3(-2.05f, DuctY - 0.75f, 0f),
                    new Vector3(0.55f, 1.7f, len + 1.4f), mat);
                Box(seg.transform, "TrenchWallR", new Vector3(2.05f, DuctY - 0.75f, 0f),
                    new Vector3(0.55f, 1.7f, len + 1.4f), mat);
            }
        }

        // 折线按 1m 一步采样（y = DuctY），供扫掠管与流光点共用。
        static List<Vector3> SamplePath(Vector3[] pts)
        {
            var samples = new List<Vector3>();
            for (int i = 0; i < pts.Length - 1; i++)
            {
                Vector3 a = pts[i], b = pts[i + 1];
                float len = Vector3.Distance(new Vector3(a.x, 0f, a.z), new Vector3(b.x, 0f, b.z));
                int steps = Mathf.Max(1, Mathf.RoundToInt(len));
                for (int s = 0; s < steps; s++)
                {
                    Vector3 p = Vector3.Lerp(a, b, (float)s / steps);
                    samples.Add(new Vector3(p.x, DuctY, p.z));
                }
            }
            Vector3 last = pts[pts.Length - 1];
            samples.Add(new Vector3(last.x, DuctY, last.z));
            return samples;
        }

        // 沿采样点扫掠圆管（Godot _build_tube：8 边环，固定 up 帧）。
        void BuildTube(List<Vector3> samples, Color color)
        {
            const int ring = 8;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            Vector3 up = Vector3.up;
            for (int i = 0; i < samples.Count - 1; i++)
            {
                Vector3 a = samples[i], b = samples[i + 1];
                Vector3 dir = (b - a).normalized;
                if (dir.sqrMagnitude < 0.25f) continue;
                Vector3 side = Vector3.Cross(dir, up).normalized;
                if (side.sqrMagnitude < 0.01f) side = Vector3.right;
                Vector3 up2 = Vector3.Cross(side, dir).normalized;
                int baseA = verts.Count;
                for (int k = 0; k <= ring; k++)
                {
                    float ang = 2f * Mathf.PI * k / ring;
                    Vector3 off = (side * Mathf.Cos(ang) + up2 * Mathf.Sin(ang)) * CableRadius;
                    verts.Add(a + off);
                    verts.Add(b + off);
                }
                for (int k = 0; k < ring; k++)
                {
                    int r0 = baseA + k * 2, r1 = baseA + (k + 1) * 2;
                    tris.Add(r0); tris.Add(r1); tris.Add(r0 + 1);
                    tris.Add(r0 + 1); tris.Add(r1); tris.Add(r1 + 1);
                }
            }
            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            var go = new GameObject("CableTube");
            go.transform.SetParent(_underGroup.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            // Godot 是 unshaded + 强自发光 + 高渲染顺序；Unity 用发光 Lit 近似
            //（Unlit 会盖过一切、地下模式外也可见，故不用 no-depth-test 做法）。
            mr.sharedMaterial = GlowMat(color, 0.9f);
        }

        void BuildWell(Well w)
        {
            Color color = LineColors[w.Line];
            // 地下井体
            var g = new GameObject("Well");
            g.transform.SetParent(_underGroup.transform, false);
            g.transform.position = new Vector3(w.Pos.x, 0f, w.Pos.z);
            var conc = Lit("#aeb9c2", 0.9f, 0f);
            var dark = Lit("#3d4852", 0.85f, 0f);
            Box(g.transform, "WellBody", new Vector3(0f, -6.1f, 0f), new Vector3(7.4f, 4.8f, 7.4f), conc);
            Cyl(g.transform, "WellShaft", new Vector3(0f, -2.3f, 0f), 2.0f, 4.2f, conc);
            Cyl(g.transform, "WellBase", new Vector3(0f, -8.6f, 0f), 3.3f, 0.35f, dark);
            // 线路同色环：Unity 无 Torus primitive，用扁圆柱色环近似（见汇报）
            Cyl(g.transform, "WellRing", new Vector3(0f, -3.9f, 0f), 3.02f, 0.18f, GlowMat(color, 0.6f));
            // 地面：检修井盖 + 线路同色环 + 电缆标识桩
            var mg = new GameObject("Manhole");
            mg.transform.SetParent(_manholeGroup.transform, false);
            mg.transform.position = new Vector3(w.Pos.x, 0f, w.Pos.z);
            var wellDark = Lit("#4a565f", 0.9f, 0f);
            Cyl(mg.transform, "ManholeCover", new Vector3(0f, 0.1f, 0f), 1.25f, 0.16f, wellDark);
            Cyl(mg.transform, "ManholeRing", new Vector3(0f, 0.19f, 0f), 1.34f, 0.08f, GlowMat(color, 0.6f));
            Box(mg.transform, "MarkerPost", new Vector3(2.1f, 0.52f, 1.4f),
                new Vector3(0.34f, 1.05f, 0.34f), Lit("#9aa7b1", 0.95f, 0f));
            Box(mg.transform, "MarkerCap", new Vector3(2.1f, 1.18f, 1.4f),
                new Vector3(0.4f, 0.3f, 0.4f), GlowMat(color, 0.6f));
        }

        void BuildBasement()
        {
            // 地下变电室（变压器下方）：底板 + 四壁 + 油箱 + 3 台开关柜 + 绿灯。
            var g = new GameObject("Basement");
            g.transform.SetParent(_underGroup.transform, false);
            g.transform.position = BasementPos;
            float w = BasementSize.x, d = BasementSize.y;
            var conc = Lit("#aeb9c2", 0.9f, 0f);
            Box(g.transform, "BaseFloor", new Vector3(0f, -8.7f, 0f), new Vector3(w, 0.5f, d), conc);
            Box(g.transform, "BaseWallN", new Vector3(0f, -5.05f, -d / 2f + 0.25f), new Vector3(w, 7.4f, 0.5f), conc);
            Box(g.transform, "BaseWallS", new Vector3(0f, -5.05f, d / 2f - 0.25f), new Vector3(w, 7.4f, 0.5f), conc);
            Box(g.transform, "BaseWallW", new Vector3(-w / 2f + 0.25f, -5.05f, 0f), new Vector3(0.5f, 7.4f, d), conc);
            Box(g.transform, "BaseWallE", new Vector3(w / 2f - 0.25f, -5.05f, 0f), new Vector3(0.5f, 7.4f, d), conc);
            Box(g.transform, "OilTank", new Vector3(-5f, -6.0f, 0f), new Vector3(9.5f, 5.0f, 6.0f), Lit("#7d8fa0", 0.45f, 0.55f));
            for (int i = 0; i < 3; i++)
            {
                Box(g.transform, "SwitchCabinet", new Vector3(3.0f + i * 3.4f, -5.75f, -6.5f),
                    new Vector3(2.9f, 5.4f, 1.9f), Lit("#5b7186", 0.45f, 0.4f));
                var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                dot.name = "CabinetLight";
                dot.transform.SetParent(g.transform, false);
                dot.transform.localPosition = new Vector3(3.0f + i * 3.4f, -4.1f, -5.5f);
                dot.transform.localScale = Vector3.one * 0.64f;
                dot.GetComponent<MeshRenderer>().sharedMaterial = GlowMat(new Color(0.22f, 0.95f, 0.48f), 1f);
            }
        }

        void BuildLights()
        {
            // 地下组独立补光（只在地下组内，随地下组显隐；太阳阴影由主控制器在地下模式下关掉）。
            Vector3[] pts =
            {
                new Vector3(-55f, -1f, 20f), new Vector3(35f, -1f, 24f),
                new Vector3(75f, -1f, 30f), new Vector3(-10f, -1f, -30f),
            };
            foreach (var p in pts)
            {
                var go = new GameObject("UnderLight");
                go.transform.SetParent(_underGroup.transform, false);
                go.transform.position = p;
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(1f, 0.95f, 0.81f); // #fff1cf
                l.intensity = 1.3f;
                l.range = 130f;
                l.shadows = LightShadows.None;
            }
        }

        // ================= 流光点 / 功率 =================

        // Godot _power_for：返回 {pow kW, dir +1 顺路径 / -1 逆路径, text, interrupted}。
        // 线路 0 光伏：pv>2 才有流；1 储能：batt>1 放电 / <-1 充电；2/3 电网/配电：
        // 孤岛中断；4 充电桩：ev>1 为 V2G 放电（方向 -1），否则充电中、无流。
        public struct LinePower
        {
            public float Pow;
            public int Dir;
            public string Text;
            public bool Interrupted;
        }

        public LinePower PowerFor(int lineIdx, float pvKw, float battKw, float gridKw, float evKw)
        {
            switch (lineIdx)
            {
                case 0:
                    if (pvKw > 2f) return new LinePower { Pow = pvKw, Dir = 1, Text = "光伏阵列 → 校园母线 / 储能柜" };
                    return new LinePower { Pow = 0f, Dir = 1, Text = "无出力（夜间 / 阴影）" };
                case 1:
                    if (battKw > 1f) return new LinePower { Pow = battKw, Dir = 1, Text = "储能柜 → 配电房母线（放电削峰）" };
                    if (battKw < -1f) return new LinePower { Pow = -battKw, Dir = -1, Text = "母线 / 光伏 → 储能柜（充电）" };
                    return new LinePower { Pow = 0f, Dir = 1, Text = "待机，无功率流动" };
                case 2:
                    if (Island) return new LinePower { Pow = 0f, Dir = 1, Text = "⚠ 已中断（孤岛运行）", Interrupted = true };
                    return new LinePower { Pow = gridKw, Dir = 1, Text = "外部电网 → 变压器" };
                case 3:
                    if (Island) return new LinePower { Pow = 0f, Dir = 1, Text = "⚠ 变压器失电，仅核心回路供电", Interrupted = true };
                    return new LinePower { Pow = gridKw, Dir = 1, Text = "配电房 → 教学楼群" };
                case 4:
                    if (evKw > 1f) return new LinePower { Pow = evKw, Dir = -1, Text = "车辆 → 校园母线（V2G 放电）" };
                    return new LinePower { Pow = 0f, Dir = 1, Text = "车辆充电中（错峰安排，见负荷曲线）" };
                default:
                    return new LinePower { Pow = 0f, Dir = 1, Text = "" };
            }
        }

        // 每帧：流光点按实时功率运动（速度标度与 charge_detail 同口径），零功率停（藏点）。
        public void UpdateFrame(float pvKw, float battKw, float gridKw, float evKw, float deltaTime)
        {
            if (!_isOn) return;
            foreach (var p in _flowPaths)
            {
                var pw = PowerFor(p.Line, pvKw, battKw, gridKw, evKw);
                bool vis = pw.Pow > 2f;
                foreach (var d in p.Dots) d.gameObject.SetActive(vis);
                if (!vis) continue;
                float speed = 0.06f + pw.Pow / 2200f;
                p.U = Mathf.Repeat(p.U + deltaTime * speed * pw.Dir, 1f);
                for (int i = 0; i < p.Dots.Count; i++)
                {
                    float u = Mathf.Repeat(p.U + (float)i / p.Dots.Count, 1f);
                    p.Dots[i].position = SampleAt(p.Samples, u);
                }
            }
        }

        static Vector3 SampleAt(List<Vector3> samples, float u)
        {
            int n = samples.Count;
            if (n == 0) return Vector3.zero;
            if (n == 1) return samples[0];
            float f = Mathf.Clamp01(u) * (n - 1);
            int i0 = (int)f;
            int i1 = Mathf.Min(i0 + 1, n - 1);
            return Vector3.Lerp(samples[i0], samples[i1], f - i0);
        }

        // 信息卡用：线路标题 / 说明 / 实时功率文案（Godot get_line_info 口径）。
        public string GetLineInfoText(int idx, float pvKw, float battKw, float gridKw, float evKw)
        {
            if (idx == -1)
                return Island ? "地下变电室：⚠ 市电中断，变电室仅维持核心回路"
                    : "地下变电室：当前购电 " + Mathf.RoundToInt(gridKw) + " kW · 变压器总容量实测 3000 kVA";
            var pw = PowerFor(idx, pvKw, battKw, gridKw, evKw);
            string powText = pw.Interrupted ? "中断"
                : pw.Pow > 2f ? Mathf.RoundToInt(pw.Pow) + " kW" : "0 kW（无功率流动）";
            return LineTitles[idx] + "｜" + powText + "｜" + pw.Text;
        }

        public string GetLineKwShort(int idx, float pvKw, float battKw, float gridKw, float evKw)
        {
            var pw = PowerFor(idx, pvKw, battKw, gridKw, evKw);
            if (pw.Interrupted) return "中断";
            return pw.Pow > 2f ? Mathf.RoundToInt(pw.Pow) + " kW" : "0 kW";
        }

        // ================= 走向小图 =================

        // 世界 -> 图内坐标：cable_map.gd _to_map（x∈[-170,170]、zGodot∈[-150,90]
        // 映射到 280x150 图区左上 (12,30) 起的区域）；此处用 Unity z（= -zGodot）。
        // 返回以图左上角为原点、y 向下的像素坐标。
        static Vector2 ToMap(Vector3 world)
        {
            return new Vector2(152f + world.x * 0.625f, 105f + (30f - world.z) * 0.625f);
        }

        void BuildCableMap()
        {
            // 单独 Canvas（ScreenSpaceOverlay），右下角 304x208（Godot 锚点右下，
            // offset -316/-300/-12/-92）；RawImage 280x150 在面板内左上 (12,30)。
            var canvasGo = new GameObject("CableMap");
            canvasGo.transform.SetParent(transform, false);
            _mapCanvas = canvasGo.AddComponent<Canvas>();
            _mapCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasGo.AddComponent<CanvasScaler>();
            canvasGo.AddComponent<GraphicRaycaster>();
            var panel = new GameObject("Panel");
            panel.transform.SetParent(canvasGo.transform, false);
            var prt = panel.AddComponent<RectTransform>();
            prt.anchorMin = new Vector2(1f, 0f);
            prt.anchorMax = new Vector2(1f, 0f);
            prt.anchoredPosition = new Vector2(-164f, 196f); // 中心 = (-316-12)/2, (-300-92)/2 取反 y
            prt.sizeDelta = new Vector2(304f, 208f);
            var pimg = panel.AddComponent<Image>();
            pimg.color = new Color(0.06f, 0.09f, 0.16f, 0.92f);
            pimg.raycastTarget = false;

            _mapTitle = MakeLabel(panel.transform, "地下电缆走向", 15, new Vector2(12f, 22f), Color.white);

            var imgGo = new GameObject("MapImage");
            imgGo.transform.SetParent(panel.transform, false);
            var irt = imgGo.AddComponent<RectTransform>();
            irt.anchorMin = new Vector2(0f, 1f);
            irt.anchorMax = new Vector2(0f, 1f);
            irt.anchoredPosition = new Vector2(12f + 140f, -30f - 75f);
            irt.sizeDelta = new Vector2(280f, 150f);
            _mapImage = imgGo.AddComponent<RawImage>();
            _mapImage.raycastTarget = false;
            _mapTex = new Texture2D(280, 150, TextureFormat.RGBA32, false);
            _mapTex.filterMode = FilterMode.Point;
            _mapImage.texture = _mapTex;

            // 主线中段标签（"1 123kW"）与端点短名：用 UI Text 叠加（Texture2D 不画文字）。
            for (int li = 0; li < 5; li++)
            {
                var t = MakeLabel(panel.transform, (li + 1) + " 0 kW", 12,
                    MapLabelAnchor(li), Color.white);
                _mapLineLabels.Add(t);
            }
            for (int i = 0; i < MapEndPoints.Length; i++)
            {
                Vector2 off = i == 0 ? new Vector2(6f, -6f) : i == 1 ? new Vector2(6f, 16f) : new Vector2(-44f, 4f);
                var t = MakeLabel(panel.transform, MapEndNames[i], 12,
                    ToMap(MapEndPoints[i]) + off + new Vector2(12f, 30f), new Color(0.80f, 0.84f, 0.88f));
                _mapEndLabels.Add(t);
            }
            RefreshMap(0f, 0f, 0f, 0f);
        }

        Vector2 MapLabelAnchor(int lineIdx)
        {
            // 主线中段：路径 40% 处采样点 + 每线偏移（cable_map.gd 用 2/5 处）。
            Vector3[] pts = LinePaths[lineIdx][0];
            var poly = new List<Vector3>();
            foreach (var p in pts) poly.Add(p);
            Vector3 mid = SamplePolyline(poly, 0.4f);
            // 面板内坐标 = 图内坐标 + (12, 30)
            return ToMap(mid) + MapLabelOff[lineIdx] + new Vector2(12f, 30f);
        }

        static Vector3 SamplePolyline(List<Vector3> pts, float u)
        {
            float total = 0f;
            var lens = new List<float>();
            for (int i = 0; i < pts.Count - 1; i++)
            {
                float l = Vector3.Distance(pts[i], pts[i + 1]);
                lens.Add(l);
                total += l;
            }
            float target = total * Mathf.Clamp01(u);
            float acc = 0f;
            for (int i = 0; i < lens.Count; i++)
            {
                if (acc + lens[i] >= target)
                    return Vector3.Lerp(pts[i], pts[i + 1], (target - acc) / Mathf.Max(0.001f, lens[i]));
                acc += lens[i];
            }
            return pts[pts.Count - 1];
        }

        Text MakeLabel(Transform parent, string text, int size, Vector2 panelPosTopLeft, Color color)
        {
            var go = new GameObject("MapLabel");
            go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            // panelPosTopLeft 以面板左上角为原点、y 向下；anchoredPosition y 向上为正，故取反。
            rt.anchoredPosition = new Vector2(panelPosTopLeft.x, -panelPosTopLeft.y);
            rt.sizeDelta = new Vector2(120f, 24f);
            var t = go.AddComponent<Text>();
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.raycastTarget = false;
            t.font = BuiltinFont();
            return t;
        }

        static Font _builtinFont;
        static Font BuiltinFont()
        {
            if (_builtinFont == null)
            {
                _builtinFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (_builtinFont == null)
                    _builtinFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }
            return _builtinFont;
        }

        // 重绘小图纹理 + 更新功率标签（主控制器每帧/状态变化时调）。
        public void RefreshMap(float pvKw, float battKw, float gridKw, float evKw)
        {
            if (_mapTex == null) return;
            var pixels = new Color32[280 * 150];
            var bg = new Color32(15, 23, 41, 255);
            for (int i = 0; i < pixels.Length; i++) pixels[i] = bg;
            _mapTex.SetPixels32(pixels);
            // 电缆：每条物理路径一条折线（支线也画，与 3D 一致）。
            for (int li = 0; li < LinePaths.Length; li++)
                for (int pi = 0; pi < LinePaths[li].Length; pi++)
                    DrawPolyline(LinePaths[li][pi], LineColors[li], 3);
            // 井：彩色圆点 + 白环。
            foreach (var w in Wells)
            {
                Vector2 mp = ToMap(w.Pos);
                DrawDisc(mp, 4, LineColors[w.Line]);
                DrawRing(mp, 5, Color.white);
            }
            _mapTex.Apply();
            for (int li = 0; li < _mapLineLabels.Count; li++)
            {
                var c = LineColors[li];
                _mapLineLabels[li].text = (li + 1) + " " + GetLineKwShort(li, pvKw, battKw, gridKw, evKw);
                _mapLineLabels[li].color = Color.white;
            }
        }

        void SetMapPixel(int x, int y, Color c)
        {
            if (x < 0 || x >= 280 || y < 0 || y >= 150) return;
            // ToMap 的 y 向下；Texture2D 的 y 向上，故翻转。
            _mapTex.SetPixel(x, 149 - y, c);
        }

        void DrawDisc(Vector2 centerTopLeft, int r, Color c)
        {
            int cx = Mathf.RoundToInt(centerTopLeft.x);
            int cy = Mathf.RoundToInt(centerTopLeft.y);
            for (int y = -r; y <= r; y++)
                for (int x = -r; x <= r; x++)
                    if (x * x + y * y <= r * r)
                        SetMapPixel(cx + x, cy + y, c);
        }

        void DrawRing(Vector2 centerTopLeft, int r, Color c)
        {
            int cx = Mathf.RoundToInt(centerTopLeft.x);
            int cy = Mathf.RoundToInt(centerTopLeft.y);
            for (int a = 0; a < 360; a += 4)
            {
                float rad = a * Mathf.Deg2Rad;
                SetMapPixel(cx + Mathf.RoundToInt(Mathf.Cos(rad) * r), cy + Mathf.RoundToInt(Mathf.Sin(rad) * r), c);
            }
        }

        void DrawPolyline(Vector3[] pts, Color c, int width)
        {
            for (int i = 0; i < pts.Length - 1; i++)
            {
                Vector2 a = ToMap(pts[i]), b = ToMap(pts[i + 1]);
                int steps = Mathf.Max(1, Mathf.RoundToInt(Vector2.Distance(a, b)));
                for (int s = 0; s <= steps; s++)
                {
                    Vector2 p = Vector2.Lerp(a, b, (float)s / steps);
                    DrawDisc(p, width / 2 + 1, c);
                }
            }
        }
    }
}
