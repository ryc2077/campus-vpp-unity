// DetailScenes.cs
// 5 处细节场景：Godot pv_detail / storage_interior / classroom_interior /
// charge_detail / dist_interior 的 Unity 移植（运行时脚本，基础几何 + URP Lit 材质）。
// 位置一律按 Godot 坐标 (x,y,z) -> Unity (x,y,-z) 转录；局部朝向以 Unity 北 (+z) 为准。
// 注意：Godot 版大量细节来自 .glb 模型（教室/配电房/储能柜/充电区/光伏逆变器），
// Unity 线没有这些 GLB，本文件全部用程序化几何重建（教室/配电房走 Godot 的
// _build_procedural 回退分支同口径），外观是示意级、非 1:1 复刻。

using System.Collections.Generic;
using UnityEngine;

namespace CampusVPP
{
    public class DetailScenes : MonoBehaviour
    {
        // ---- 位置（Godot -> Unity，z 取反）----
        // 教室 / 光伏屋顶：Godot (-14, 0, -85.5)；光伏组 Godot (-14, 14.15, -85.5)
        public static readonly Vector3 ClassroomPos = new Vector3(-14f, 0f, 85.5f);
        public static readonly Vector3 PvPos = new Vector3(-14f, 14.15f, 85.5f);
        // 储能站：Godot (108, 0, 38)；配电房：Godot (125, 0, 38)
        public static readonly Vector3 StoragePos = new Vector3(108f, 0f, -38f);
        public static readonly Vector3 DistPos = new Vector3(125f, 0f, -38f);
        // 充电区：Godot (44, 0, 76)（campus.json charge.pos）
        public static readonly Vector3 ChargePos = new Vector3(44f, 0f, -76f);

        // 储能：总容量 215 kWh（strategies.json 注：100kW/215kWh 为公开典型模块，
        // 非学校实测），保留线 119.57 kWh = 55.61%。
        public const float StorageCapacityKwh = 215f;
        public const float ReserveKwh = 119.57f;
        public const float ReserveSoc = 119.57f / 215f; // 0.5561

        GameObject _pvRoot, _storageRoot, _classroomRoot, _chargeRoot, _distRoot;

        // 储能动态件
        Transform _fanBlade;
        readonly List<Transform> _flowDots = new List<Transform>();
        readonly List<Material> _flowMats = new List<Material>();
        Material _socLightMat;
        Transform _socFill;
        float _soc = 0.9f;
        // 储能站外壳（四面墙，共用一个材质；Godot campus.set_shell_translucent 对应物）
        Material _shellMat;
        bool _shellOpen;

        // 教室动态件
        readonly List<Transform> _acLouvers = new List<Transform>();
        readonly List<Material> _acLedMats = new List<Material>();
        Transform _thermoFill;
        Material _thermoMat;
        GameObject _coolFx, _warmFx;

        // 充电区动态件（V2G 弧线）
        LineRenderer _arcLine;
        readonly List<Transform> _arcDots = new List<Transform>();
        readonly List<Material> _arcDotMats = new List<Material>();
        Vector3 _arcFrom, _arcMid, _arcTo; // 弧线本地坐标（相对充电区根节点）
        float _arcTime;

        // 配电房动态件
        readonly List<Transform> _meterNeedles = new List<Transform>();

        public void Setup()
        {
            _pvRoot = BuildPv();
            _storageRoot = BuildStorage();
            _classroomRoot = BuildClassroom();
            _chargeRoot = BuildCharge();
            _distRoot = BuildDist();
            SetVisible("overview");
        }

        // 只显示指定场景的根节点；overview（或空）时只留充电弧线可见
        //（Godot main.gd：弧线在总览与充电场景都可见）。
        public void SetVisible(string sceneKey)
        {
            if (_pvRoot == null) return;
            _pvRoot.SetActive(sceneKey == "pv");
            _storageRoot.SetActive(sceneKey == "storage");
            _classroomRoot.SetActive(sceneKey == "classroom");
            _distRoot.SetActive(sceneKey == "dist");
            bool arcOn = sceneKey == "charge" || sceneKey == "overview" || string.IsNullOrEmpty(sceneKey);
            _chargeRoot.SetActive(arcOn);
            // 进储能场景自动开壳（Godot main.gd：进场前 shell_open=true）；离开则关壳。
            SetStorageShellTransparent(sceneKey == "storage");
        }

        // 储能站外壳半透明开关（Godot campus.set_shell_translucent 对应物）：
        // 开：壳体 alpha 0.22 可透视内部电池柜；关：不透明 alpha 1.0。
        public void SetStorageShellTransparent(bool open)
        {
            _shellOpen = open;
            if (_shellMat == null) return;
            Color c = _shellMat.color;
            if (open)
            {
                c.a = 0.22f;
                _shellMat.color = c;
                _shellMat.SetFloat("_Surface", 1f);
                _shellMat.SetFloat("_Blend", 0f);
                _shellMat.SetFloat("_ZWrite", 0f);
                _shellMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _shellMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _shellMat.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                _shellMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            else
            {
                c.a = 1f;
                _shellMat.color = c;
                _shellMat.SetFloat("_Surface", 0f);
                _shellMat.SetFloat("_ZWrite", 1f);
                _shellMat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                _shellMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry;
            }
        }

        // ================= 基础工具 =================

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

        static Material Glow(string hex, float energy = 1.4f)
        {
            var m = Lit(hex, 0.4f, 0f);
            m.EnableKeyword("_EMISSION");
            Color c;
            ColorUtility.TryParseHtmlString(hex, out c);
            m.SetColor("_EmissionColor", c * energy);
            return m;
        }

        static Material Transparent(string hex, float alpha)
        {
            var m = Lit(hex, 0.4f, 0f);
            Color c;
            ColorUtility.TryParseHtmlString(hex, out c);
            c.a = alpha;
            m.color = c;
            m.SetFloat("_Surface", 1f); // Transparent
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_AlphaClip", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.DisableKeyword("_ALPHATEST_ON");
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return m;
        }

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
            // Unity 圆柱 primitive 高 2、直径 2：缩放到 (2r, h, 2r) 再除以 2。
            go.transform.localScale = new Vector3(radius, height * 0.5f, radius);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static GameObject Sphere(Transform parent, string name, Vector3 pos, float radius, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = Vector3.one * radius * 2f;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        static GameObject Root(string name, Vector3 pos, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            return go;
        }

        // ================= 1. 光伏屋顶 =================
        // campus_builder._build_pv_array：好学楼 w=88、d=17、h=14，2 行 x 4 列，
        // 板 (w*0.16, 0.18, d*0.32) = (14.08, 0.18, 5.44)，y = h+0.75；
        // 支座 (0.3, 0.5, 0.3)，y = h+0.55。局部 z 取反转 Unity。
        GameObject BuildPv()
        {
            var root = Root("PvDetail", PvPos, transform);
            float w = 88f, d = 17f;
            var panelMat = Lit("#1d4e89", 0.35f, 0.55f);
            var frameMat = Lit("#c8d2dc", 0.5f, 0.3f);
            for (int r = 0; r < 2; r++)
            {
                for (int c = 0; c < 4; c++)
                {
                    float px = -w * 0.28f + c * w * 0.19f;
                    float pzGodot = -d * 0.22f + r * d * 0.44f;
                    // 板顶 y：Godot 绝对 14.75，根节点在 14.15 -> 局部 0.6；支座局部 0.4。
                    Box(root.transform, "Panel", new Vector3(px, 0.6f, -pzGodot),
                        new Vector3(w * 0.16f, 0.18f, d * 0.32f), panelMat);
                    // 银色边框：比板面略大一圈的薄框底板（示意）
                    Box(root.transform, "PanelFrame", new Vector3(px, 0.48f, -pzGodot),
                        new Vector3(w * 0.16f + 0.24f, 0.06f, d * 0.32f + 0.24f), frameMat);
                    Box(root.transform, "PanelPost", new Vector3(px, 0.4f, -pzGodot),
                        new Vector3(0.3f, 0.5f, 0.3f), frameMat);
                }
            }
            // 逆变器箱（pv_detail.gd 回退分支：GLB 无逆变器时保留；Unity 无 GLB，故常留）
            var invMat = Lit("#5b7186", 0.45f, 0.4f);
            Box(root.transform, "Inverter", new Vector3(14f, 1.0f, 0f),
                new Vector3(2.4f, 2.0f, 1.4f), invMat);
            Box(root.transform, "InverterLed", new Vector3(14f, 1.6f, 0.75f),
                new Vector3(0.3f, 0.3f, 0.06f), Glow("#38f27a", 1.4f));
            return root;
        }

        // ================= 2. 储能站 =================
        // storage_interior.gd 实测口径：3 台电池柜局部中心 x -2.4/-0.8/0.8，
        // PCS 柜中心 2.4；柜体宽 1.3、高 2.55、前脸 z 0.5；屋顶板顶 y 5.375；
        // PCS 风扇平放小盘 r0.20、中心 (1.95, 2.605, 0)；流光点 9 颗 r0.08。
        GameObject BuildStorage()
        {
            var root = Root("StorageDetail", StoragePos, transform);
            var cabMat = Lit("#4a5865", 0.4f, 0.5f);
            var pcsMat = Lit("#5b7186", 0.45f, 0.4f);
            float[] xs = { -2.4f, -0.8f, 0.8f };
            foreach (float x in xs)
                Box(root.transform, "BatteryCabinet", new Vector3(x, 1.275f, 0f),
                    new Vector3(1.3f, 2.55f, 1.0f), cabMat);
            Box(root.transform, "PcsCabinet", new Vector3(2.4f, 1.275f, 0f),
                new Vector3(1.3f, 2.55f, 1.0f), pcsMat);
            // 柜顶：PCS 风扇盘 + 叶片（绕 Y 转）
            Cyl(root.transform, "PcsFanDisc", new Vector3(1.95f, 2.605f, 0f), 0.2f, 0.1f, cabMat);
            _fanBlade = Box(root.transform, "PcsFanBlade", new Vector3(1.95f, 2.675f, 0f),
                new Vector3(0.34f, 0.03f, 0.1f), Lit("#d7dde3", 0.4f, 0.5f)).transform;
            // 能量流光点：3 列 x 3 行，z 0.58 贴柜前脸
            for (int i = 0; i < 9; i++)
            {
                var m = Glow("#34d399", 1.4f);
                var dot = Sphere(root.transform, "FlowDot",
                    new Vector3(-2.4f + (i % 3) * 1.6f, 0.3f + (i / 3) * 1.035f, 0.58f),
                    0.08f, m);
                _flowDots.Add(dot.transform);
                _flowMats.Add(m);
            }
            // 顶棚 + 检修灯带（灯带底面贴屋顶顶面 y 5.375，中心 5.415）
            Box(root.transform, "Roof", new Vector3(0f, 5.2f, 0f),
                new Vector3(9f, 0.35f, 2.4f), Lit("#9aa7b1", 0.95f, 0f));
            // 外壳四面墙（与顶棚同 footprint：x ±4.5、z ±1.2、高 5.4；共用 _shellMat，
            // SetStorageShellTransparent 切半透明。Godot campus.storage_shell 对应物）。
            _shellMat = Lit("#7e8b98", 0.4f, 0.5f);
            Box(root.transform, "ShellFront", new Vector3(0f, 2.7f, 1.2f),
                new Vector3(9f, 5.4f, 0.15f), _shellMat);
            Box(root.transform, "ShellBack", new Vector3(0f, 2.7f, -1.2f),
                new Vector3(9f, 5.4f, 0.15f), _shellMat);
            Box(root.transform, "ShellLeft", new Vector3(-4.5f, 2.7f, 0f),
                new Vector3(0.15f, 5.4f, 2.4f), _shellMat);
            Box(root.transform, "ShellRight", new Vector3(4.5f, 2.7f, 0f),
                new Vector3(0.15f, 5.4f, 2.4f), _shellMat);
            Box(root.transform, "RoofPostL", new Vector3(-4.2f, 2.6f, 1.0f),
                new Vector3(0.3f, 5.2f, 0.3f), cabMat);
            Box(root.transform, "RoofPostR", new Vector3(4.2f, 2.6f, 1.0f),
                new Vector3(0.3f, 5.2f, 0.3f), cabMat);
            Box(root.transform, "LightStrip", new Vector3(0f, 5.415f, 0f),
                new Vector3(8.0f, 0.08f, 0.3f), Glow("#fff3d6", 1.0f));
            // SOC 指示：立柱 + 填充条 + 保留线刻度（55.61% 高度处）
            Box(root.transform, "SocGauge", new Vector3(4.6f, 1.275f, 0.7f),
                new Vector3(0.3f, 2.55f, 0.1f), Lit("#37424c", 0.6f, 0.2f));
            _socLightMat = Glow("#34d399", 1.2f);
            var fill = Box(root.transform, "SocFill", new Vector3(4.6f, 0.1f, 0.76f),
                new Vector3(0.34f, 1f, 0.06f), _socLightMat);
            _socFill = fill.transform;
            Box(root.transform, "ReserveTick", new Vector3(4.6f, 2.55f * ReserveSoc, 0.78f),
                new Vector3(0.6f, 0.06f, 0.06f), Glow("#facc15", 1.2f));
            SetSoc(_soc);
            return root;
        }

        // SOC 高绿、低红（保留线 55.61% 以下偏红）；填充条高度 = SOC * 2.55。
        public void SetSoc(float soc01)
        {
            _soc = Mathf.Clamp01(soc01);
            if (_socLightMat != null)
            {
                Color c = Color.Lerp(new Color(0.89f, 0.26f, 0.21f), new Color(0.20f, 0.83f, 0.60f), _soc);
                _socLightMat.color = c;
                _socLightMat.SetColor("_EmissionColor", c * 1.2f);
            }
            if (_socFill != null)
            {
                float h = Mathf.Max(0.05f, 2.55f * _soc);
                _socFill.localScale = new Vector3(0.34f, h, 0.06f);
                _socFill.localPosition = new Vector3(4.6f, 0.1f + h * 0.5f, 0.76f);
            }
        }

        // storage_interior.update_frame：风扇转速随 |battKw|，流光点充电蓝 / 放电绿。
        public void UpdateStorageFrame(float battKw, float deltaTime)
        {
            if (_storageRoot == null || !_storageRoot.activeSelf) return;
            if (_fanBlade != null)
                _fanBlade.Rotate(0f, -(Mathf.Abs(battKw) > 1f ? 9f : 0.6f) * deltaTime * Mathf.Rad2Deg, 0f);
            Color col = battKw < -1f ? new Color(0.22f, 0.74f, 0.97f) : new Color(0.20f, 0.83f, 0.60f);
            bool active = Mathf.Abs(battKw) > 1f;
            _arcTime += deltaTime;
            for (int i = 0; i < _flowDots.Count; i++)
            {
                _flowMats[i].color = col;
                _flowMats[i].SetColor("_EmissionColor", col * 1.4f);
                _flowDots[i].gameObject.SetActive(active);
                if (!active) continue;
                float u = Mathf.Repeat(_arcTime * (0.12f + Mathf.Abs(battKw) / 300f) + (float)i / 9f, 1f);
                if (battKw < -1f) u = 1f - u;
                Vector3 p = _flowDots[i].localPosition;
                p.y = 0.3f + u * 2.07f;
                _flowDots[i].localPosition = p;
            }
        }

        // ================= 3. 教室 =================
        // classroom_interior._build_procedural：实测 9.68m x 7.26m、层高 3.5m。
        // Godot 黑板在北墙（-z）；Unity 北为 +z，故黑板/空调/讲台一律放在 +z 侧，
        // 课桌椅面朝 +z（北），椅在桌的南侧（z-0.55）。南墙（-z）留 3m 剖切口。
        GameObject BuildClassroom()
        {
            var root = Root("ClassroomDetail", ClassroomPos, transform);
            const float W = 9.68f, D = 7.26f, H = 3.5f;
            var floorMat = Lit("#cbb894", 0.9f, 0f);
            var wallMat = Lit("#f3ede0", 0.9f, 0f);
            var ceilMat = Lit("#f5f2ea", 0.9f, 0f);
            Box(root.transform, "Floor", new Vector3(0f, 0.05f, 0f), new Vector3(W, 0.1f, D), floorMat);
            Box(root.transform, "Ceiling", new Vector3(0f, H + 0.05f, 0f), new Vector3(W, 0.1f, D), ceilMat);
            // 北墙（+z，黑板墙）、东墙、西墙
            Box(root.transform, "WallNorth", new Vector3(0f, H / 2f, D / 2f), new Vector3(W, H, 0.15f), wallMat);
            Box(root.transform, "WallEast", new Vector3(W / 2f, H / 2f, 0f), new Vector3(0.15f, H, D), wallMat);
            Box(root.transform, "WallWest", new Vector3(-W / 2f, H / 2f, 0f), new Vector3(0.15f, H, D), wallMat);
            // 南墙（-z）：左右两段 + 门楣，中间留 3m 剖切口
            float segW = (W - 3f) / 2f;
            Box(root.transform, "WallSouthL", new Vector3(-(1.5f + segW / 2f), H / 2f, -D / 2f),
                new Vector3(segW, H, 0.15f), wallMat);
            Box(root.transform, "WallSouthR", new Vector3(1.5f + segW / 2f, H / 2f, -D / 2f),
                new Vector3(segW, H, 0.15f), wallMat);
            Box(root.transform, "WallSouthLintel", new Vector3(0f, H - 0.4f, -D / 2f),
                new Vector3(3f, 0.8f, 0.15f), wallMat);
            // 黑板（北墙）+ 讲台
            Box(root.transform, "Blackboard", new Vector3(0f, 1.7f, D / 2f - 0.12f),
                new Vector3(4.6f, 1.3f, 0.08f), Lit("#2e5d43", 0.6f, 0f));
            Box(root.transform, "Lectern", new Vector3(0f, 0.5f, D / 2f - 0.9f),
                new Vector3(2.0f, 1.0f, 0.7f), Lit("#8a6f4d", 0.9f, 0f));
            // 课桌椅：6 排 x 4 列（Godot：x=-3.3+c*2.2，z=-1.6+r*1.05；Unity z 取反）
            var deskMat = Lit("#a9805a", 0.9f, 0f);
            var chairMat = Lit("#5b7186", 0.9f, 0f);
            for (int r = 0; r < 6; r++)
            {
                for (int c = 0; c < 4; c++)
                {
                    float x = -3.3f + c * 2.2f;
                    float z = 1.6f - r * 1.05f;
                    Box(root.transform, "DeskTop", new Vector3(x, 0.70f, z),
                        new Vector3(1.1f, 0.08f, 0.55f), deskMat);
                    foreach (float lx in new[] { -0.48f, 0.48f })
                        foreach (float lz in new[] { -0.22f, 0.22f })
                            Box(root.transform, "DeskLeg", new Vector3(x + lx, 0.33f, z + lz),
                                new Vector3(0.06f, 0.66f, 0.06f), deskMat);
                    Box(root.transform, "ChairSeat", new Vector3(x, 0.45f, z - 0.55f),
                        new Vector3(0.95f, 0.07f, 0.45f), chairMat);
                    foreach (float lx in new[] { -0.40f, 0.40f })
                        foreach (float lz in new[] { -0.72f, -0.38f })
                            Box(root.transform, "ChairLeg", new Vector3(x + lx, 0.21f, z + lz),
                                new Vector3(0.05f, 0.42f, 0.05f), chairMat);
                    Box(root.transform, "ChairBack", new Vector3(x, 0.68f, z - 0.75f),
                        new Vector3(0.9f, 0.46f, 0.04f), chairMat);
                }
            }
            // 2 台空调（北墙两侧，美的 KFR-120LW 柜机示意为壁挂分体）
            foreach (float ax in new[] { -3.6f, 3.6f })
            {
                Box(root.transform, "AC", new Vector3(ax, 2.9f, D / 2f - 0.25f),
                    new Vector3(1.5f, 0.5f, 0.35f), Lit("#eef2f5", 0.4f, 0f));
                var louver = Box(root.transform, "ACLouver", new Vector3(ax, 2.68f, D / 2f - 0.42f),
                    new Vector3(1.3f, 0.08f, 0.06f), Lit("#b8c4ce", 0.4f, 0f));
                _acLouvers.Add(louver.transform);
                var ledMat = Glow("#888888", 0.4f);
                Box(root.transform, "ACLed", new Vector3(ax + 0.55f, 2.9f, D / 2f - 0.44f),
                    new Vector3(0.12f, 0.12f, 0.05f), ledMat);
                _acLedMats.Add(ledMat);
            }
            // 墙面温度计（东墙）+ 填充条
            Box(root.transform, "Thermometer", new Vector3(W / 2f - 0.12f, 1.9f, 0.5f),
                new Vector3(0.06f, 1.1f, 0.35f), Lit("#e8e2d4", 0.9f, 0f));
            _thermoMat = Glow("#2fbf71", 0.5f);
            var fill = Box(root.transform, "ThermoFill", new Vector3(W / 2f - 0.12f, 1.55f, 0.5f),
                new Vector3(0.07f, 0.5f, 0.2f), _thermoMat);
            _thermoFill = fill.transform;
            // 冷气 / 热浪气流板（半透明，默认隐藏）
            _coolFx = Box(root.transform, "CoolFx", new Vector3(0f, 1.9f, 1.2f),
                new Vector3(8.0f, 2.2f, 2.4f), Transparent("#3399ff", 0.18f));
            _coolFx.SetActive(false);
            _warmFx = Box(root.transform, "WarmFx", new Vector3(0f, 1.9f, -0.5f),
                new Vector3(8.0f, 2.2f, 2.4f), Transparent("#ff7314", 0.15f));
            _warmFx.SetActive(false);
            // 窗户（东、西墙各 2 扇亮窗）
            var winMat = Glow("#bcdcf5", 0.5f);
            foreach (float wx in new[] { -W / 2f + 0.08f, W / 2f - 0.08f })
                foreach (float wz in new[] { -1.8f, 1.8f })
                    Box(root.transform, "Window", new Vector3(wx, 2.0f, wz),
                        new Vector3(0.06f, 1.5f, 1.4f), winMat);
            // 室内补光：两盏暖色聚光灯对打南/北墙 + 一盏窄锥补南墙西端
            AddSpot(root.transform, "FillSpotNorth", new Vector3(0f, 1.8f, 0.4f), Vector3.forward, 120f, 1.5f);
            AddSpot(root.transform, "FillSpotSouth", new Vector3(0f, 1.8f, -0.4f), Vector3.back, 120f, 1.5f);
            var sp3 = AddSpot(root.transform, "FillSpotSouthWest", new Vector3(-2.2f, 1.8f, -1.0f),
                new Vector3(-3.8f, 0.7f, -3.6f) - new Vector3(-2.2f, 1.8f, -1.0f), 25f, 0.8f);
            sp3.range = 4f;
            return root;
        }

        static Light AddSpot(Transform parent, string name, Vector3 pos, Vector3 dir, float angle, float energy)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            var sp = go.AddComponent<Light>();
            sp.type = LightType.Spot;
            sp.color = new Color(1f, 0.88f, 0.70f); // #ffe0b3
            sp.intensity = energy;
            sp.spotAngle = angle;
            sp.range = 5f;
            sp.shadows = LightShadows.None;
            return sp;
        }

        // classroom_interior.set_ac：导风板摆动、LED、温度计填充与颜色、气流板显隐。
        public void SetAc(bool on, float tempC, float t)
        {
            foreach (var lv in _acLouvers)
            {
                Vector3 e = lv.localEulerAngles;
                e.x = (on ? 0.55f + 0.25f * Mathf.Sin(t * 3f) : 0.05f) * Mathf.Rad2Deg;
                lv.localEulerAngles = e;
            }
            foreach (var m in _acLedMats)
            {
                m.SetColor("_EmissionColor", (on ? new Color(0.22f, 0.95f, 0.48f) : new Color(0.53f, 0.53f, 0.53f)) * (on ? 1.6f : 0.2f));
                m.color = on ? new Color(0.22f, 0.95f, 0.48f) : new Color(0.53f, 0.53f, 0.53f);
            }
            if (_thermoFill != null)
            {
                float frac = Mathf.Clamp((tempC - 15f) / 22f, 0.04f, 1f);
                _thermoFill.localScale = new Vector3(0.07f, 0.5f * frac, 0.2f);
                _thermoFill.localPosition = new Vector3(_thermoFill.localPosition.x, 1.35f + 0.55f * frac, _thermoFill.localPosition.z);
                Color col = tempC < 24f ? new Color(0.23f, 0.51f, 0.77f)
                    : tempC > 28f ? new Color(0.89f, 0.34f, 0.30f) : new Color(0.18f, 0.75f, 0.44f);
                _thermoMat.color = col;
                _thermoMat.SetColor("_EmissionColor", col * 0.5f);
            }
            if (_coolFx != null) _coolFx.SetActive(on);
            if (_warmFx != null) _warmFx.SetActive(!on && tempC > 26.3f);
        }

        // ================= 4. 充电区 V2G =================
        // campus_builder._build_charge：地面垫 (30, 0.1, 18)，3 辆车 cx=-9/0/9，
        // 充电桩 (cx, 1.0, -6.5)Godot -> Unity z +6.5；车顶 SOC 条按 base_soc 缩放。
        // V2G 弧线 charge_detail.gd：二次贝塞尔 from (44,2,76) mid (54,9,20) to (108,3,38)
        // （Godot）-> Unity z 取反；12 个流光点，放电橙 / 充电蓝。
        GameObject BuildCharge()
        {
            var root = Root("ChargeDetail", ChargePos, transform);
            Box(root.transform, "ChargePad", new Vector3(0f, 0.05f, 0f),
                new Vector3(30f, 0.1f, 18f), Lit("#3a4550", 0.9f, 0f));
            string[] colors = { "#3b82c4", "#c4534e", "#d7dde3" };
            float[] socs = { 0.62f, 0.55f, 0.71f };
            var wheelMat = Lit("#1c2126", 0.6f, 0.2f);
            for (int i = 0; i < 3; i++)
            {
                float cx = -9f + i * 9f;
                Color carCol;
                ColorUtility.TryParseHtmlString(colors[i], out carCol);
                var carMat = Lit(colors[i], 0.35f, 0.4f);
                var cabinMat = Lit(colors[i], 0.35f, 0.4f);
                cabinMat.color = carCol * 0.85f;
                // 充电桩（Godot z -6.5 -> Unity +6.5）
                Box(root.transform, "ChargePile", new Vector3(cx, 1.0f, 6.5f),
                    new Vector3(0.9f, 2.0f, 0.8f), Lit("#0f8a7d", 0.5f, 0.3f));
                // 车身 + 车舱
                Box(root.transform, "CarBody", new Vector3(cx, 0.60f, 0f),
                    new Vector3(3.9f, 1.0f, 1.8f), carMat);
                Box(root.transform, "CarCabin", new Vector3(cx - 0.2f, 1.40f, 0f),
                    new Vector3(2.0f, 0.7f, 1.6f), cabinMat);
                // 车轮：圆柱横置（轴沿 z）
                foreach (float wx in new[] { -1.2f, 1.2f })
                    foreach (float wz in new[] { -0.95f, 0.95f })
                    {
                        var wh = Cyl(root.transform, "Wheel", new Vector3(cx + wx, 0.45f, wz), 0.35f, 0.25f, wheelMat);
                        wh.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    }
                // 车顶 SOC 条（1.1m，中心落在车舱顶中点，按 SOC 缩放 x）
                var fill = Box(root.transform, "CarSocBar",
                    new Vector3((cx - 0.2f) - 1.1f * (1f - socs[i]) / 2f, 1.84f, 0f),
                    new Vector3(1.1f * socs[i], 0.18f, 0.3f), Glow("#2fbf71", 0.8f));
                fill.transform.localScale = new Vector3(1.1f * socs[i], 0.18f, 0.3f);
            }
            // V2G 弧线（本地坐标 = 世界坐标 - 充电区根节点位置）
            _arcFrom = new Vector3(44f, 2f, -76f) - ChargePos;
            _arcMid = new Vector3(54f, 9f, -20f) - ChargePos;
            _arcTo = new Vector3(108f, 3f, -38f) - ChargePos;
            var lineGo = new GameObject("V2gArc");
            lineGo.transform.SetParent(root.transform, false);
            _arcLine = lineGo.AddComponent<LineRenderer>();
            _arcLine.useWorldSpace = false;
            _arcLine.positionCount = 33;
            _arcLine.startWidth = 0.12f;
            _arcLine.endWidth = 0.12f;
            var lineMat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            lineMat.color = new Color(0.98f, 0.57f, 0.09f, 0.35f);
            _arcLine.material = lineMat;
            for (int s = 0; s <= 32; s++)
                _arcLine.SetPosition(s, Bezier((float)s / 32f));
            for (int i = 0; i < 12; i++)
            {
                var m = Glow("#fb923c", 1.5f);
                var dot = Sphere(root.transform, "ArcDot", Bezier((float)i / 12f), 0.22f, m);
                _arcDots.Add(dot.transform);
                _arcDotMats.Add(m);
            }
            return root;
        }

        Vector3 Bezier(float u)
        {
            Vector3 a = Vector3.Lerp(_arcFrom, _arcMid, u);
            Vector3 b = Vector3.Lerp(_arcMid, _arcTo, u);
            return Vector3.Lerp(a, b, u);
        }

        // charge_detail.update_frame：放电（evKw>1）橙色、否则日间时段蓝色；
        // active = 放电 或 7.5h < hour < 17.5h；与光伏出力无关（雨天也不隐藏）。
        public void UpdateChargeFrame(float evKw, float hour, float deltaTime)
        {
            if (_chargeRoot == null || !_chargeRoot.activeSelf) return;
            bool discharging = evKw > 1f;
            bool active = discharging || (hour > 7.5f && hour < 17.5f);
            Color col = discharging ? new Color(0.98f, 0.57f, 0.24f) : new Color(0.22f, 0.74f, 0.97f);
            if (_arcLine != null) _arcLine.gameObject.SetActive(active);
            _arcTime += deltaTime;
            for (int i = 0; i < _arcDots.Count; i++)
            {
                _arcDotMats[i].color = col;
                _arcDotMats[i].SetColor("_EmissionColor", col * 1.5f);
                _arcDots[i].gameObject.SetActive(active);
                if (!active) continue;
                float u = Mathf.Repeat(_arcTime * (0.06f + evKw / 2200f) + (float)i / 12f, 1f);
                if (discharging) u = 1f - u;
                _arcDots[i].localPosition = Bezier(u);
            }
        }

        // ================= 5. 配电房 =================
        // dist_interior._build_procedural：15m x 9m、高 4.5m；开关柜北墙一排 4 台，
        // 母线铜排沿北墙顶部，电缆沟地面暗槽，调度台，警示牌。北 = +z。
        GameObject BuildDist()
        {
            var root = Root("DistDetail", DistPos, transform);
            const float W = 15f, D = 9f, H = 4.5f;
            var wallMat = Lit("#dfe9f2", 0.85f, 0f);
            Box(root.transform, "Floor", new Vector3(0f, 0.05f, 0f), new Vector3(W, 0.1f, D), Lit("#9aa5ad", 0.85f, 0f));
            Box(root.transform, "Ceiling", new Vector3(0f, H + 0.05f, 0f), new Vector3(W, 0.1f, D), Lit("#e8e2d4", 0.85f, 0f));
            Box(root.transform, "WallNorth", new Vector3(0f, H / 2f, D / 2f), new Vector3(W, H, 0.15f), wallMat);
            Box(root.transform, "WallEast", new Vector3(W / 2f, H / 2f, 0f), new Vector3(0.15f, H, D), wallMat);
            Box(root.transform, "WallWest", new Vector3(-W / 2f, H / 2f, 0f), new Vector3(0.15f, H, D), wallMat);
            // 南墙（-z）：门洞左右两段 + 门楣（门洞宽 2.4）
            float seg = (W - 2.4f) / 2f;
            Box(root.transform, "WallSouthL", new Vector3(-(1.2f + seg / 2f), H / 2f, -D / 2f),
                new Vector3(seg, H, 0.15f), wallMat);
            Box(root.transform, "WallSouthR", new Vector3(1.2f + seg / 2f, H / 2f, -D / 2f),
                new Vector3(seg, H, 0.15f), wallMat);
            Box(root.transform, "WallSouthLintel", new Vector3(0f, H - 0.5f, -D / 2f),
                new Vector3(2.4f, 1.0f, 0.15f), wallMat);
            // 开关柜：北墙一排 4 台 + 表盘 + 表针 + 状态灯
            for (int i = 0; i < 4; i++)
            {
                float x = -5.4f + i * 3.6f;
                Box(root.transform, "SwitchCabinet", new Vector3(x, 1.4f, D / 2f - 0.6f),
                    new Vector3(2.6f, 2.8f, 1.0f), Lit("#5b7186", 0.45f, 0.4f));
                Box(root.transform, "MeterDial", new Vector3(x, 2.2f, D / 2f - 1.12f),
                    new Vector3(1.6f, 0.9f, 0.06f), Lit("#f5f2ea", 0.85f, 0f));
                var needle = Box(root.transform, "MeterNeedle", new Vector3(x, 2.2f, D / 2f - 1.16f),
                    new Vector3(0.06f, 0.7f, 0.03f), Glow("#dc2626", 0.6f));
                _meterNeedles.Add(needle.transform);
                Box(root.transform, "CabinetLed", new Vector3(x + 1.0f, 2.6f, D / 2f - 1.12f),
                    new Vector3(0.18f, 0.18f, 0.05f), Glow("#38f27a", 1.2f));
            }
            // 母线铜排（沿北墙顶部）
            Box(root.transform, "Busbar", new Vector3(0f, 3.6f, D / 2f - 0.5f),
                new Vector3(13.0f, 0.18f, 0.18f), Lit("#b87333", 0.35f, 0.85f));
            // 电缆沟（地面暗槽，Godot z +1.5 -> Unity -1.5）
            Box(root.transform, "CableTrench", new Vector3(0f, 0.12f, -1.5f),
                new Vector3(12.0f, 0.06f, 1.2f), Lit("#37424c", 0.85f, 0f));
            // 调度台（Godot z +2.2/+2.0 -> Unity -2.2/-2.0）
            Box(root.transform, "DispatchDesk", new Vector3(3.5f, 0.6f, -2.2f),
                new Vector3(3.4f, 1.2f, 1.0f), Lit("#2b3a46", 0.5f, 0.3f));
            Box(root.transform, "DispatchScreen", new Vector3(3.5f, 1.35f, -2.0f),
                new Vector3(3.0f, 0.9f, 0.08f), Lit("#0e7490", 0.3f, 0.2f));
            // 警示牌（北墙）
            Box(root.transform, "WarningSign", new Vector3(-6.0f, 2.6f, D / 2f - 0.12f),
                new Vector3(1.8f, 1.0f, 0.06f), Lit("#facc15", 0.85f, 0f));
            return root;
        }

        // dist_interior.set_load_rate：表针随负载率摆动 -35° ~ +35°。
        public void SetLoadRate(float rate)
        {
            float z = Mathf.Lerp(-35f, 35f, Mathf.Clamp(rate, 0f, 1.2f) / 1.2f);
            foreach (var n in _meterNeedles)
            {
                Vector3 e = n.localEulerAngles;
                e.z = z;
                n.localEulerAngles = e;
            }
        }
    }
}
