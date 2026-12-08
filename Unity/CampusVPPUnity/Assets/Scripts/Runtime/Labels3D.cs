// Labels3D.cs
// 3D 标签：Godot labels.gd 的 Unity 移植（运行时脚本）。
// 内容与锚点照搬 main.gd _setup_labels + data/campus.json（Godot (x,y,z) -> Unity (x,y,-z)）。
// 用 Unity TextMesh（3D 文字，字体由 Setup 传入）+ 每帧 Billboard 朝向相机。
// 简化（见汇报）：Godot 的深度遮挡射线检测、屏幕空间去重叠（9 档微调、20px 净空）、
// 顶栏/场景栏钳制、窄屏缩减均未移植——标签只做朝向相机 + 相机背后隐藏 +
// 按距离缩放（模拟 Godot Label3D fixed_size 的等屏尺寸效果）。

using System.Collections.Generic;
using UnityEngine;

namespace CampusVPP
{
    public class Labels3D : MonoBehaviour
    {
        struct LabelDef
        {
            public string Text;
            public Color Color;
            public int Prio;
            public Vector3 Anchor;
            public bool DynamicSoc;
            public LabelDef(string text, string hex, int prio, Vector3 anchor, bool dynamicSoc = false)
            {
                Text = text;
                Color c;
                ColorUtility.TryParseHtmlString(hex, out c);
                Color = c;
                Prio = prio;
                Anchor = anchor;
                DynamicSoc = dynamicSoc;
            }
        }

        // ---- 楼名（campus.json buildings：锚点 y = height + 2，pos 为 (x, zGodot)）----
        // Godot -> Unity：(x, h+2, -zGodot)。
        static readonly LabelDef[] BuildingLabels =
        {
            new LabelDef("好学", "#17557f", 5, new Vector3(-14f, 16f, 85.5f)),
            new LabelDef("立德", "#17557f", 6, new Vector3(-14f, 16f, 35.5f)),
            new LabelDef("明德", "#17557f", 7, new Vector3(-14f, 16f, -7.5f)),
            new LabelDef("启方", "#17557f", 6, new Vector3(80f, 16f, 15f)),
            new LabelDef("励学", "#17557f", 7, new Vector3(80f, 16f, -22.5f)),
            new LabelDef("艺体馆", "#17557f", 5, new Vector3(-106f, 20f, 120f)),
            new LabelDef("大美轩", "#17557f", 8, new Vector3(-19f, 16f, 120f)),
            new LabelDef("创造力中心", "#17557f", 8, new Vector3(32f, 34f, 114f)),
            new LabelDef("大诚厅", "#17557f", 5, new Vector3(71f, 16f, 120f)),
            new LabelDef("餐厅", "#17557f", 5, new Vector3(124f, 13f, 105f)),
            new LabelDef("学术报告厅", "#17557f", 5, new Vector3(124f, 16f, 50f)),
            new LabelDef("宿舍", "#17557f", 6, new Vector3(132f, 14f, -55f)),
            new LabelDef("大美轩南附楼", "#17557f", 8, new Vector3(-19f, 10f, 104f)),
            new LabelDef("塔南附楼", "#17557f", 8, new Vector3(72f, 12f, 80f)),
            new LabelDef("配电房", "#17557f", 2, new Vector3(125f, 10f, -38f)),
        };

        // ---- 额外标签（campus.json labels_extra + main.gd _setup_labels 手写项）----
        static readonly LabelDef[] ExtraLabels =
        {
            // labels_extra：屋顶光伏 Godot (-14, 16.5, -85.5)；配电变压器 Godot (140, 8.8, 38)
            new LabelDef("屋顶光伏", "#ca8a04", 1, new Vector3(-14f, 16.5f, 85.5f)),
            new LabelDef("配电变压器", "#0284c7", 2, new Vector3(140f, 8.8f, -38f)),
            // 操场 Godot (-109, 5, -18)；池塘 Godot (77, 2.5, 58)；
            // 充电区 Godot (44, 8.4, 76)；南门 Godot (0, 8.5, 71)
            new LabelDef("操场 · 田径场", "#c2503f", 4, new Vector3(-109f, 5f, 18f)),
            new LabelDef("池塘", "#2e7f86", 8, new Vector3(77f, 2.5f, -58f)),
            new LabelDef("充电区 · V2G", "#9a3412", 3, new Vector3(44f, 8.4f, -76f)),
            new LabelDef("南门", "#17557f", 6, new Vector3(0f, 8.5f, -71f)),
            // 储能 SOC 动态标签：Godot (108, 9.6, 38)，初始 "储能柜 · SOC 90%"
            new LabelDef("储能柜 · SOC 90%", "#047857", 0, new Vector3(108f, 9.6f, -38f), true),
        };

        class LabelItem
        {
            public Transform Tf;
            public TextMesh Tm;
            public Vector3 Anchor;
            public bool DynamicSoc;
        }

        readonly List<LabelItem> _items = new List<LabelItem>();
        TextMesh _socLabel;
        Camera _cam;
        Font _font;

        // Godot 口径：fixed_size 下屏上字高约 16px（窄屏 13px）；此处按距离缩放模拟：
        // worldHeight = 16 * 2 * dist * tan(fov/2) / viewportHeight。
        // 换算系数按 720p / fov 55° 计：worldHeight ≈ 0.0231 * dist。
        const float TargetScreenPx = 16f;
        const float ReferenceViewportH = 720f;

        public void Setup(Font font, Camera cam)
        {
            _font = font;
            _cam = cam;
            foreach (var def in BuildingLabels) AddLabel(def);
            foreach (var def in ExtraLabels) AddLabel(def);
        }

        void AddLabel(LabelDef def)
        {
            var go = new GameObject("Label_" + def.Text);
            go.transform.SetParent(transform, false);
            go.transform.position = def.Anchor;
            var tm = go.AddComponent<TextMesh>();
            tm.text = def.Text;
            tm.font = _font;
            tm.fontSize = 64;
            // Godot：font_size 64 + 小 pixel_size（大字号光栅保清晰、小世界尺寸）；
            // Unity TextMesh 无 pixel_size，用 characterSize 缩小：64 * 0.02 ≈ 1.28 单位基准高，
            // 再由每帧距离缩放换算到目标屏上字高（见 Update）。
            tm.characterSize = 0.02f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = def.Color;
            // TextMesh 无描边（Godot 有 16px 白描边）：靠深色字 + 亮底场景辨认，见汇报。
            var item = new LabelItem { Tf = go.transform, Tm = tm, Anchor = def.Anchor, DynamicSoc = def.DynamicSoc };
            _items.Add(item);
            if (def.DynamicSoc) _socLabel = tm;
        }

        // 更新储能 SOC 动态标签（Godot set_dynamic_text，main.gd 每帧刷新 SOC 值）。
        public void SetSoc(float soc01)
        {
            if (_socLabel != null)
                _socLabel.text = "储能柜 · SOC " + Mathf.RoundToInt(Mathf.Clamp01(soc01) * 100f) + "%";
        }

        public void SetVisible(bool on)
        {
            gameObject.SetActive(on);
        }

        void LateUpdate()
        {
            if (_cam == null) return;
            Vector3 camPos = _cam.transform.position;
            Vector3 camFwd = _cam.transform.forward;
            float fovTan = Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float vpH = _cam.pixelHeight > 0 ? _cam.pixelHeight : ReferenceViewportH;
            foreach (var item in _items)
            {
                Vector3 to = item.Anchor - camPos;
                float dist = to.magnitude;
                // 相机背后 -> 隐藏（Godot camera.is_position_behind 同口径）。
                if (dist < 0.1f || Vector3.Dot(camFwd, to) <= 0f)
                {
                    item.Tf.gameObject.SetActive(false);
                    continue;
                }
                item.Tf.gameObject.SetActive(true);
                // Billboard：文字面朝相机。
                item.Tf.LookAt(camPos, Vector3.up);
                // 距离缩放：目标屏上字高 TargetScreenPx（Godot fixed_size 同口径）。
                // 基准字高 = fontSize * characterSize（= 64 * 0.02 = 1.28 单位）；
                // 目标世界字高 = TargetScreenPx * 2 * dist * tan(fov/2) / vpH。
                float targetWorldH = TargetScreenPx * 2f * dist * fovTan / vpH;
                float s = targetWorldH / (64f * 0.02f);
                item.Tf.localScale = Vector3.one * s;
            }
        }
    }
}
