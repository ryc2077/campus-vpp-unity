// CampusBuilder.cs
// 程序化搭建校园场景（URP + ProBuilder），供编辑器菜单与 CI 批处理调用。
// 坐标：Unity x 向东、z 向北（Blender x 东、y 北 → Unity z = Blender y）。单位：米。
// 用法（编辑器）：Campus → Build Campus Scene / Render Aerial Screenshot / Build Windows Player
// 用法（CI）：-executeMethod CampusBuilder.BuildWindowsPlayer / CampusBuilder.RenderAerialScreenshot
// 注意：本文件在 Assets/Scripts/Editor 下，只进编辑器程序集，不进播放器。

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class CampusBuilder
{
    public const string ScenePath = "Assets/Scenes/Campus.unity";
    public const string ScreenshotPath = "screenshots/aerial.png";
    public const string BuildDir = "Build/Windows";
    public const string BuildExe = "Build/Windows/CampusVPPUnity.exe";

    const int ShotW = 1536;
    const int ShotH = 1024;

    static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();
    static System.Random Rng;

    // ---------------- URP ----------------

    static void EnsureURP()
    {
        const string pipelinePath = "Assets/Rendering/URP.asset";
        const string rendererPath = "Assets/Rendering/URPRenderer.asset";
        var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
        if (pipeline == null)
        {
            Directory.CreateDirectory("Assets/Rendering");
            var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(rendererData, rendererPath);
            pipeline = ScriptableObject.CreateInstance<UniversalRenderPipelineAsset>();
            var so = new SerializedObject(pipeline);
            var list = so.FindProperty("m_RendererDataList");
            if (list != null)
            {
                list.ClearArray();
                list.InsertArrayElementAtIndex(0);
                list.GetArrayElementAtIndex(0).objectReferenceValue = rendererData;
                so.ApplyModifiedProperties();
            }
            AssetDatabase.CreateAsset(pipeline, pipelinePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[Campus] created URP pipeline asset");
        }
        GraphicsSettings.renderPipelineAsset = pipeline;
        QualitySettings.renderPipeline = pipeline;
    }

    // ---------------- 材质 ----------------

    static Color Hex(string h)
    {
        Color c;
        ColorUtility.TryParseHtmlString(h, out c);
        return c;
    }

    static Material Mat(string key, string hex, float smooth = 0.85f, float metal = 0f)
    {
        if (Mats.TryGetValue(key, out var m)) return m;
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        m = new Material(shader);
        m.color = Hex(hex);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        Mats[key] = m;
        return m;
    }

    static void CreateMaterials()
    {
        Mat("ground", "#5C7A45");        // 草地底色（偏深绿）
        Mat("fieldA", "#6E9A55");         // 球场浅绿条纹
        Mat("fieldB", "#4E7A3E");         // 球场深绿条纹
        Mat("track", "#A85440");          // 跑道砖红
        Mat("trackline", "#E8E4DA");      // 跑道白线
        Mat("road", "#475A77");           // 沥青蓝灰
        Mat("roadline", "#C8C84A");       // 道路黄绿中心线
        Mat("dash", "#E8E8E8");           // 道路白虚线
        Mat("plaza", "#C8BEBD");          // 广场浅暖灰
        Mat("pond", "#A8C4A0");           // 池塘淡绿水面
        Mat("pondbank", "#B8B2A8");       // 池塘石岸
        Mat("white", "#EDE8DC");          // 米白墙
        Mat("redwall", "#9E5A4E");        // 红棕墙
        Mat("redcol", "#A85A48");         // 红棕柱
        Mat("darkroof", "#4A4E57");       // 深灰屋顶
        Mat("lightroof", "#B0B7C0");      // 浅灰屋顶（大美轩/大诚厅，附录定）
        Mat("gymroof", "#8FA9BC");        // 艺体馆浅钢蓝屋顶
        Mat("whiteroof", "#E8E8E8");      // 餐厅白屋顶
        Mat("pinkroof", "#CECBD8");       // 报告厅浅灰带粉屋顶
        Mat("whitecap", "#E8EBEE");       // 塔顶白盖
        Mat("glass", "#A8B4BE", 0.55f, 0.45f); // 玻璃幕墙
        Mat("window", "#2E3440", 0.4f, 0.1f);  // 深色窗带
        Mat("trunk", "#5A4632");          // 树干
        Mat("leaf", "#496A57");           // 深绿树冠
        Mat("leafGold", "#989A34");       // 金黄行道树
        Mat("leafLight", "#5B7A42");      // 黄绿灌木
        Mat("grass", "#4F5C2F");          // 草丛
        Mat("sign", "#D8B13C");           // 广场黄牌
        Mat("gateRoof", "#3E434C");       // 门房屋顶深灰
    }

    // ---------------- 基础工具 ----------------

    static GameObject Box(string name, Vector3 center, Vector3 size, string matKey, Transform parent = null)
    {
        var pb = ProBuilderMesh.CreateShape(ShapeType.Cube, PivotLocation.Center);
        var go = pb.gameObject;
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.position = center;
        go.transform.localScale = size;
        var r = go.GetComponent<MeshRenderer>();
        if (r != null) r.sharedMaterial = Mat(matKey, "#FFFFFF");
        return go;
    }

    // 注意：上面 Box 用 Mat(key, "#FFFFFF") 取已建材质；颜色以 CreateMaterials 为准。
    // 平面四边形合并网格（用于道路虚线等扁平装饰），y 为恒定高度。
    static Mesh MergeFlatQuads(List<(float x0, float z0, float x1, float z1)> rects, float y)
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        var uvs = new List<Vector2>();
        foreach (var r in rects)
        {
            int b = verts.Count;
            verts.Add(new Vector3(r.x0, y, r.z0));
            verts.Add(new Vector3(r.x1, y, r.z0));
            verts.Add(new Vector3(r.x1, y, r.z1));
            verts.Add(new Vector3(r.x0, y, r.z1));
            tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
            tris.Add(b); tris.Add(b + 3); tris.Add(b + 2);
            uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(1, 0));
            uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(0, 1));
        }
        var m = new Mesh();
        m.SetVertices(verts);
        m.SetTriangles(tris, 0);
        m.SetUVs(0, uvs);
        m.RecalculateNormals();
        return m;
    }

    static GameObject FlatMeshGO(string name, Mesh mesh, string matKey, Transform parent = null)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = Mat(matKey, "#FFFFFF");
        return go;
    }

    // 体育场形（南北向长轴）轮廓点：直道在 x=±R、z ∈ [-halfStraight, halfStraight]，
    // 两端半圆圆心 (0, ±halfStraight)、半径 R。返回按逆时针排列的点。
    static List<Vector2> StadiumOutline(float cx, float cz, float radius, float halfStraight, int arcSegs = 24)
    {
        var pts = new List<Vector2>();
        // 东直道：从北端到南端
        pts.Add(new Vector2(cx + radius, cz + halfStraight));
        pts.Add(new Vector2(cx + radius, cz - halfStraight));
        // 南半圆：从东到西（经南端），圆心 (cx, cz-half)
        for (int i = 1; i < arcSegs; i++)
        {
            float ang = -Mathf.PI * i / arcSegs; // 0° → -180°
            pts.Add(new Vector2(cx + radius * Mathf.Cos(ang), cz - halfStraight + radius * Mathf.Sin(ang)));
        }
        // 西直道：从南端到北端
        pts.Add(new Vector2(cx - radius, cz - halfStraight));
        pts.Add(new Vector2(cx - radius, cz + halfStraight));
        // 北半圆：从西到东（经北端），圆心 (cx, cz+half)
        for (int i = 1; i < arcSegs; i++)
        {
            float ang = Mathf.PI - Mathf.PI * i / arcSegs; // 180° → 0°
            pts.Add(new Vector2(cx + radius * Mathf.Cos(ang), cz + halfStraight + radius * Mathf.Sin(ang)));
        }
        return pts;
    }

    // 两条同参数轮廓之间的环带网格（外圈与内圈点数相同、顺序相同）。
    static Mesh RingMesh(List<Vector2> outer, List<Vector2> inner, float y)
    {
        int n = outer.Count;
        var verts = new List<Vector3>();
        var tris = new List<int>();
        var uvs = new List<Vector2>();
        for (int i = 0; i < n; i++)
        {
            verts.Add(new Vector3(outer[i].x, y, outer[i].y));
            verts.Add(new Vector3(inner[i].x, y, inner[i].y));
            uvs.Add(new Vector2(outer[i].x * 0.02f, outer[i].y * 0.02f));
            uvs.Add(new Vector2(inner[i].x * 0.02f, inner[i].y * 0.02f));
        }
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            int o0 = i * 2, i0 = i * 2 + 1, o1 = j * 2, i1 = j * 2 + 1;
            tris.Add(o0); tris.Add(o1); tris.Add(i0);
            tris.Add(i0); tris.Add(o1); tris.Add(i1);
        }
        var m = new Mesh();
        m.SetVertices(verts);
        m.SetTriangles(tris, 0);
        m.SetUVs(0, uvs);
        m.RecalculateNormals();
        return m;
    }

    // 凸多边形扇形填充（用于球场内盘、池塘水面）。
    static Mesh FanMesh(List<Vector2> outline, float y)
    {
        int n = outline.Count;
        var verts = new List<Vector3>();
        var tris = new List<int>();
        var uvs = new List<Vector2>();
        var cx = 0f; var cz = 0f;
        foreach (var p in outline) { cx += p.x; cz += p.y; }
        cx /= n; cz /= n;
        verts.Add(new Vector3(cx, y, cz));
        uvs.Add(new Vector2(0.5f, 0.5f));
        for (int i = 0; i < n; i++)
        {
            verts.Add(new Vector3(outline[i].x, y, outline[i].y));
            uvs.Add(new Vector2((outline[i].x - cx) * 0.01f + 0.5f, (outline[i].y - cz) * 0.01f + 0.5f));
        }
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            tris.Add(0); tris.Add(i + 1); tris.Add(j + 1);
        }
        var m = new Mesh();
        m.SetVertices(verts);
        m.SetTriangles(tris, 0);
        m.SetUVs(0, uvs);
        m.RecalculateNormals();
        return m;
    }

    // ---------------- 场地 ----------------

    static void BuildGround(Transform root)
    {
        // 地面 420x420，草地底色，y=0
        Box("Ground", new Vector3(0, -0.25f, 0), new Vector3(LayoutData.GroundSize, 0.5f, LayoutData.GroundSize), "ground", root);
        // 远景底面（.blend 背景林带远超 420 地面，北到 y=608；大底面托住航拍边缘，不露虚空）
        Box("BackgroundGround", new Vector3(0, -0.6f, 0), new Vector3(1200f, 0.5f, 1200f), "ground", root);
    }

    static void BuildTrackAndField(Transform root)
    {
        float cx = LayoutData.TrackCx, cz = LayoutData.TrackCz;
        float rOut = LayoutData.TrackRadius;                 // 46
        float rIn = LayoutData.TrackRadius - LayoutData.TrackLaneWidth; // 38
        float half = LayoutData.TrackStraight / 2f;          // 42
        var outer = StadiumOutline(cx, cz, rOut, half);
        var inner = StadiumOutline(cx, cz, rIn, half);
        FlatMeshGO("Track", RingMesh(outer, inner, 0.06f), "track", root);
        // 球场内盘：条纹草（程序化条纹贴图，条纹沿 z 向交替）
        var fieldMesh = FanMesh(inner, 0.05f);
        var fieldGO = FlatMeshGO("Field", fieldMesh, "fieldA", root);
        var stripeTex = new Texture2D(8, 128, TextureFormat.RGB24, false);
        for (int y = 0; y < 128; y++)
        {
            var c = ((y / 16) % 2 == 0) ? Hex("#6E9A55") : Hex("#4E7A3E");
            for (int x = 0; x < 8; x++) stripeTex.SetPixel(x, y, c);
        }
        stripeTex.Apply();
        var fieldMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        fieldMat.mainTexture = SaveAndLoadTexture(stripeTex, "Assets/Textures/field-stripes.png");
        fieldMat.SetFloat("_Smoothness", 0.9f);
        fieldGO.GetComponent<MeshRenderer>().sharedMaterial = fieldMat;
    }

    static void BuildCourts(Transform root)
    {
        // 三块篮球场（.blend 实测 s3_court_*）：北场、南场、东场
        BuildCourt(root, "CourtNorth", LayoutData.CourtNorthCx, LayoutData.CourtNorthCz, LayoutData.CourtNorthW, LayoutData.CourtNorthD);
        BuildCourt(root, "CourtSouth", LayoutData.CourtSouthCx, LayoutData.CourtSouthCz, LayoutData.CourtSouthW, LayoutData.CourtSouthD);
        BuildCourt(root, "CourtEast", LayoutData.CourtEastCx, LayoutData.CourtEastCz, LayoutData.CourtEastW, LayoutData.CourtEastD);
    }

    static void BuildCourt(Transform root, string name, float cx, float cz, float w, float d)
    {
        // 硬地球场：绿面 + 白边线/中线/中圈（程序化贴图）
        var tex = new Texture2D(128, 64, TextureFormat.RGB24, false);
        var green = Hex("#4E7A3E");
        var white = Hex("#E8E8E0");
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 128; x++)
            {
                bool border = x < 2 || x >= 126 || y < 2 || y >= 62;
                bool midline = x == 63 || x == 64;
                float dx = (x - 64f) / 64f, dy = (y - 32f) / 32f;
                bool circle = Mathf.Abs(Mathf.Sqrt(dx * dx + dy * dy) - 0.28f) < 0.02f;
                tex.SetPixel(x, y, (border || midline || circle) ? white : green);
            }
        tex.Apply();
        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        mat.mainTexture = SaveAndLoadTexture(tex, "Assets/Textures/court-" + name + ".png");
        mat.SetFloat("_Smoothness", 0.9f);
        var rects = new List<(float, float, float, float)> { (cx - w / 2f, cz - d / 2f, cx + w / 2f, cz + d / 2f) };
        var go = FlatMeshGO(name, MergeFlatQuads(rects, 0.04f), "fieldA", root);
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
    }

    static void BuildRoads(Transform root)
    {
        // 四条主路（.blend 实测）：西/东宽 10、长 222、中心 z=29；北宽 8、长 330；南宽 14、长 330
        float ewLen = LayoutData.RoadEastWestLength;
        float ewC = LayoutData.RoadEastWestCenterZ;
        float nsLen = LayoutData.RoadNorthSouthLength;
        Box("RoadWest", new Vector3(LayoutData.RoadWestX, 0.02f, ewC), new Vector3(LayoutData.RoadWidth, 0.04f, ewLen), "road", root);
        Box("RoadEast", new Vector3(LayoutData.RoadEastX, 0.02f, ewC), new Vector3(LayoutData.RoadWidth, 0.04f, ewLen), "road", root);
        Box("RoadNorth", new Vector3(0, 0.02f, LayoutData.RoadNorthZ), new Vector3(nsLen, 0.04f, LayoutData.RoadNorthWidth), "road", root);
        Box("RoadSouth", new Vector3(0, 0.02f, LayoutData.RoadSouthZ), new Vector3(nsLen, 0.04f, LayoutData.RoadSouthWidth), "road", root);
        // 黄绿中心线（细长条）
        Box("RoadWestLine", new Vector3(LayoutData.RoadWestX, 0.05f, ewC), new Vector3(0.3f, 0.02f, ewLen), "roadline", root);
        Box("RoadEastLine", new Vector3(LayoutData.RoadEastX, 0.05f, ewC), new Vector3(0.3f, 0.02f, ewLen), "roadline", root);
        Box("RoadNorthLine", new Vector3(0, 0.05f, LayoutData.RoadNorthZ), new Vector3(nsLen, 0.02f, 0.3f), "roadline", root);
        Box("RoadSouthLine", new Vector3(0, 0.05f, LayoutData.RoadSouthZ), new Vector3(nsLen, 0.02f, 0.3f), "roadline", root);
        // 南北向步道 s3_walkway (33,31.5)，6×125
        Box("Walkway", new Vector3(LayoutData.WalkwayCx, 0.02f, LayoutData.WalkwayCz), new Vector3(LayoutData.WalkwayW, 0.04f, LayoutData.WalkwayD), "plaza", root);
        // 白虚线（合并成一个网格）：沿四条路，每 6m 一段 3m 白线；范围按路的实际起止
        var rects = new List<(float, float, float, float)>();
        for (float z = ewC - ewLen / 2f + 6f; z < ewC + ewLen / 2f - 3f; z += 6f)
        {
            rects.Add((LayoutData.RoadWestX - 3f, z, LayoutData.RoadWestX - 2.7f, z + 3f));
            rects.Add((LayoutData.RoadWestX + 2.7f, z, LayoutData.RoadWestX + 3f, z + 3f));
            rects.Add((LayoutData.RoadEastX - 3f, z, LayoutData.RoadEastX - 2.7f, z + 3f));
            rects.Add((LayoutData.RoadEastX + 2.7f, z, LayoutData.RoadEastX + 3f, z + 3f));
        }
        for (float x = -nsLen / 2f + 6f; x < nsLen / 2f - 3f; x += 6f)
        {
            rects.Add((x, LayoutData.RoadNorthZ - 3f, x + 3f, LayoutData.RoadNorthZ - 2.7f));
            rects.Add((x, LayoutData.RoadNorthZ + 2.7f, x + 3f, LayoutData.RoadNorthZ + 3f));
            rects.Add((x, LayoutData.RoadSouthZ - 3f, x + 3f, LayoutData.RoadSouthZ - 2.7f));
            rects.Add((x, LayoutData.RoadSouthZ + 2.7f, x + 3f, LayoutData.RoadSouthZ + 3f));
        }
        FlatMeshGO("RoadDashes", MergeFlatQuads(rects, 0.06f), "dash", root);
    }

    static void BuildPlazaAndGate(Transform root)
    {
        // 广场：浅暖灰铺装 + 程序化网格拼花贴图
        var plazaGO = Box("Plaza", new Vector3(LayoutData.PlazaCx, 0.03f, LayoutData.PlazaCz),
            new Vector3(LayoutData.PlazaW, 0.06f, LayoutData.PlazaD), "plaza", root);
        var tex = new Texture2D(256, 128, TextureFormat.RGB24, false);
        var baseC = Hex("#C8BEBD");
        var lineC = Hex("#9A8F8C");
        for (int y = 0; y < 128; y++)
            for (int x = 0; x < 256; x++)
                tex.SetPixel(x, y, (x % 32 == 0 || y % 32 == 0) ? lineC : baseC);
        tex.Apply();
        var plazaMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        plazaMat.mainTexture = SaveAndLoadTexture(tex, "Assets/Textures/plaza-grid.png");
        plazaMat.SetFloat("_Smoothness", 0.9f);
        plazaGO.GetComponent<MeshRenderer>().sharedMaterial = plazaMat;
        // 门房小亭两座：深灰坡顶（用平板代替）+ 米白墙
        foreach (float gx in new[] { -14f, 14f })
        {
            Box("Gatehouse", new Vector3(gx, 1.75f, LayoutData.GatehouseZ), new Vector3(8f, 3.5f, 6f), "white", root);
            Box("GatehouseRoof", new Vector3(gx, 3.8f, LayoutData.GatehouseZ), new Vector3(9f, 0.6f, 7f), "gateRoof", root);
        }
        // 广场黄牌
        Box("YellowSign", new Vector3(LayoutData.YellowSignX, 2f, LayoutData.YellowSignZ), new Vector3(1f, 4f, 3f), "sign", root);
    }

    static void BuildPond(Transform root)
    {
        // 肾形近似为椭圆盘（缩放圆），石岸为稍大的浅灰椭圆盘垫底
        float cx = LayoutData.PondCx, cz = LayoutData.PondCz;
        int segs = 48;
        var bankPts = new List<Vector2>();
        var waterPts = new List<Vector2>();
        for (int i = 0; i < segs; i++)
        {
            float a = 2f * Mathf.PI * i / segs;
            // 肾形：东侧微凹，用半径调制近似
            float kidney = 1f - 0.16f * Mathf.Max(0f, Mathf.Cos(a + 0.6f));
            float rw = LayoutData.PondW / 2f * LayoutData.PondBankScale * kidney;
            float rd = LayoutData.PondD / 2f * LayoutData.PondBankScale * kidney;
            bankPts.Add(new Vector2(cx + rw * Mathf.Cos(a), cz + rd * Mathf.Sin(a)));
            float w2 = LayoutData.PondW / 2f * kidney;
            float d2 = LayoutData.PondD / 2f * kidney;
            waterPts.Add(new Vector2(cx + w2 * Mathf.Cos(a), cz + d2 * Mathf.Sin(a)));
        }
        FlatMeshGO("PondBank", FanMesh(bankPts, 0.05f), "pondbank", root);
        FlatMeshGO("Pond", FanMesh(waterPts, 0.07f), "pond", root);
        // 池塘西南角灰色尖顶小亭：方柱 + 四棱锥顶（ProBuilder Cone）
        Box("PavilionBase", new Vector3(cx - 24f, 1.2f, cz - 10f), new Vector3(4f, 2.4f, 4f), "white", root);
        var cone = ProBuilderMesh.CreateShape(ShapeType.Cone, PivotLocation.Center);
        cone.gameObject.name = "PavilionRoof";
        cone.gameObject.transform.SetParent(root, false);
        cone.gameObject.transform.position = new Vector3(cx - 24f, 3.4f, cz - 10f);
        cone.gameObject.transform.localScale = new Vector3(5f, 2.4f, 5f);
        cone.gameObject.GetComponent<MeshRenderer>().sharedMaterial = Mat("gateRoof", "#FFFFFF");
    }

    // ---------------- 楼栋 ----------------

    static void BuildOneBuilding(LayoutData.Building b, Transform root)
    {
        var go = new GameObject(b.name);
        go.transform.SetParent(root, false);
        // 主体
        Box(b.name + "_Body", new Vector3(b.cx, b.h / 2f, b.cz), new Vector3(b.w, b.h, b.d), b.wall, go.transform);
        // 屋顶平板（略出檐）
        Box(b.name + "_Roof", new Vector3(b.cx, b.h + 0.25f, b.cz), new Vector3(b.w + 0.8f, 0.5f, b.d + 0.8f), b.roof, go.transform);
        // 窗带：每层南北立面各一条深色带
        float floorH = b.h / b.floors;
        for (int f = 0; f < b.floors; f++)
        {
            float y = floorH * (f + 0.55f);
            Box(b.name + "_WinS" + f, new Vector3(b.cx, y, b.cz + b.d / 2f + 0.06f), new Vector3(b.w * 0.92f, 1.1f, 0.12f), "window", go.transform);
            Box(b.name + "_WinN" + f, new Vector3(b.cx, y, b.cz - b.d / 2f - 0.06f), new Vector3(b.w * 0.92f, 1.1f, 0.12f), "window", go.transform);
        }
        // 教学翼：南立面红棕柱阵列
        if (b.wall == "white" && b.roof == "darkroof" && b.w > 40f)
        {
            for (float x = b.cx - b.w / 2f + 4f; x < b.cx + b.w / 2f - 2f; x += 6f)
                Box(b.name + "_Col", new Vector3(x, b.h / 2f, b.cz + b.d / 2f + 0.08f), new Vector3(0.7f, b.h, 0.25f), "redcol", go.transform);
        }
    }

    static void BuildBuildings(Transform root)
    {
        foreach (var b in LayoutData.NorthAndEast) BuildOneBuilding(b, root);
        foreach (var b in LayoutData.Wings) BuildOneBuilding(b, root);
        // 塔顶白盖：40×40 平顶肋纹大挑檐（用平板 + 肋纹条近似）
        LayoutData.Building tower = default;
        foreach (var b in LayoutData.NorthAndEast)
            if (b.name == "创造力中心塔") tower = b;
        Box("TowerCap", new Vector3(tower.cx, tower.h + 1.2f, tower.cz), new Vector3(40f, 1.5f, 40f), "whitecap", root);
        for (int i = -4; i <= 4; i++)
            Box("TowerCapRib", new Vector3(tower.cx + i * 4.4f, tower.h + 2.1f, tower.cz), new Vector3(0.5f, 0.4f, 40f), "whitecap", root);
        // 塔身红棕竖板点缀
        Box("TowerAccent", new Vector3(tower.cx - 10f, tower.h / 2f, tower.cz + tower.d / 2f + 0.08f), new Vector3(1.2f, tower.h * 0.8f, 0.25f), "redcol", root);
    }

    static void BuildCorridors(Transform root)
    {
        // 连廊（.blend 实测，z 3.5~3.9 的盖板）：北庭两条、南庭两条、东庭两条
        var corridors = new (float x, float z, float len)[]
        {
            (-28f, 60.5f, 33f), (-16f, 60.5f, 33f),
            (-28f, 14f, 26f), (-16f, 14f, 26f),
            (66f, -3.75f, 20.5f), (78f, -3.75f, 20.5f),
        };
        foreach (var c in corridors)
            Box("Corridor", new Vector3(c.x, 3.7f, c.z), new Vector3(3f, 0.4f, c.len), "white", root);
    }

    static void BuildPavilion(Transform root)
    {
        // 池塘西南角小亭 v5_pavilion (52,-70)，5×5、高 4.3
        float cx = 52f, cz = -70f;
        Box("PavilionBase", new Vector3(cx, 0.15f, cz), new Vector3(5f, 0.3f, 5f), "plaza", root);
        foreach (var sx in new[] { -2f, 2f })
            foreach (var sz in new[] { -2f, 2f })
                Box("PavilionPost", new Vector3(cx + sx, 1.8f, cz + sz), new Vector3(0.3f, 3.3f, 0.3f), "redcol", root);
        Box("PavilionRoof", new Vector3(cx, 3.8f, cz), new Vector3(6f, 0.25f, 6f), "darkroof", root);
        Box("PavilionRoofTop", new Vector3(cx, 4.05f, cz), new Vector3(4f, 0.25f, 4f), "darkroof", root);
    }

    static void BuildRoofDetails(Transform root)
    {
        // 五翼楼梯塔（.blend 实测）：西组三翼两端到 16.4m，启方东端到 16.4m，励学东端仅到 14.4m
        var wingTowers = new (float x, float z, float top)[]
        {
            (-56.5f, 85.5f, 16.4f), (28.5f, 85.5f, 16.4f),
            (-56.5f, 35.5f, 16.4f), (28.5f, 35.5f, 16.4f),
            (-56.5f, -7.5f, 16.4f), (28.5f, -7.5f, 16.4f),
            (122.5f, 15f, 16.4f), (122.5f, -22.5f, 14.4f),
        };
        foreach (var t in wingTowers)
        {
            float h = t.top - 14f;
            Box("WingStairTower", new Vector3(t.x, 14f + h / 2f, t.z), new Vector3(3f, h, 3f), "white", root);
            if (t.top > 15f)
                Box("WingStairTowerCap", new Vector3(t.x, t.top + 0.05f, t.z), new Vector3(3.4f, 0.1f, 3.4f), "darkroof", root);
        }
        // 各楼屋顶梯房（.blend 实测位置，4×3；3 层楼到 13.85m、4 层楼到 16.85m；大美轩梯房位置未单独提取，暂略）
        var stairs = new (float x, float z, float roof, float top)[]
        {
            (-131f, 120f, 11f, 13.85f),   // 艺体馆
            (109f, 105f, 11f, 13.85f),    // 餐厅
            (60.5f, 120f, 14f, 16.85f),   // 大诚厅
            (121.2f, -55f, 14f, 16.85f),  // 宿舍
            (110.2f, 50f, 14f, 16.85f),   // 报告厅
            (38.5f, -3.8f, 10f, 12.85f),  // 连廊低翼
            (66f, 80f, 11f, 13.85f),      // 塔南附楼
        };
        foreach (var s in stairs)
            Box("RoofStair", new Vector3(s.x, (s.roof + s.top) / 2f, s.z), new Vector3(4f, s.top - s.roof, 3f), "white", root);
    }

    // ---------------- 树与草 ----------------

    // 按目标尺寸生成共享网格：先按 ProBuilder 默认形状建，再按实测包围盒把顶点缩放到目标尺寸。
    static Mesh SharedMeshFromShape(ShapeType shape, Vector3 size)
    {
        var pb = ProBuilderMesh.CreateShape(shape, PivotLocation.Center);
        var mesh = pb.GetComponent<MeshFilter>().sharedMesh;
        var b = mesh.bounds.size;
        var s = new Vector3(size.x / b.x, size.y / b.y, size.z / b.z);
        var verts = mesh.vertices;
        for (int i = 0; i < verts.Length; i++) verts[i] = Vector3.Scale(verts[i], s);
        mesh.vertices = verts;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        UnityEngine.Object.DestroyImmediate(pb.gameObject);
        return mesh;
    }

    static void PlaceTree(Transform parent, Mesh trunkMesh, Mesh canopyMesh, float x, float z, float s, string leafKey)
    {
        var trunk = new GameObject("TreeTrunk");
        trunk.transform.SetParent(parent, false);
        trunk.transform.position = new Vector3(x, 1.5f * s, z);
        trunk.AddComponent<MeshFilter>().sharedMesh = trunkMesh;
        trunk.AddComponent<MeshRenderer>().sharedMaterial = Mat("trunk", "#FFFFFF");
        var canopy = new GameObject("TreeCanopy");
        canopy.transform.SetParent(parent, false);
        canopy.transform.position = new Vector3(x, (3f + 2.2f) * s, z);
        canopy.transform.localScale = new Vector3(s, s * 0.85f, s);
        canopy.AddComponent<MeshFilter>().sharedMesh = canopyMesh;
        canopy.AddComponent<MeshRenderer>().sharedMaterial = Mat(leafKey, "#FFFFFF");
    }

    static bool InsideStadium(float x, float z, float radius)
    {
        // 点到跑道中轴线段的距离 < radius 即在体育场形内
        float cx = LayoutData.TrackCx, cz = LayoutData.TrackCz;
        float half = LayoutData.TrackStraight / 2f;
        float tz = Mathf.Clamp(z, cz - half, cz + half);
        float dx = x - cx, dz = z - tz;
        return dx * dx + dz * dz < radius * radius;
    }

    static bool InsideBuilding(float x, float z, float pad)
    {
        foreach (var b in LayoutData.NorthAndEast)
            if (Mathf.Abs(x - b.cx) < b.w / 2f + pad && Mathf.Abs(z - b.cz) < b.d / 2f + pad) return true;
        foreach (var b in LayoutData.Wings)
            if (Mathf.Abs(x - b.cx) < b.w / 2f + pad && Mathf.Abs(z - b.cz) < b.d / 2f + pad) return true;
        return false;
    }

    static bool InsideRoad(float x, float z)
    {
        float ew = LayoutData.RoadWidth / 2f + 1f;
        if (Mathf.Abs(x - LayoutData.RoadWestX) < ew || Mathf.Abs(x - LayoutData.RoadEastX) < ew) return true;
        if (Mathf.Abs(z - LayoutData.RoadNorthZ) < LayoutData.RoadNorthWidth / 2f + 1f) return true;
        if (Mathf.Abs(z - LayoutData.RoadSouthZ) < LayoutData.RoadSouthWidth / 2f + 1f) return true;
        return false;
    }

    static bool InsideCourt(float x, float z, float pad)
    {
        if (Mathf.Abs(x - LayoutData.CourtNorthCx) < LayoutData.CourtNorthW / 2f + pad &&
            Mathf.Abs(z - LayoutData.CourtNorthCz) < LayoutData.CourtNorthD / 2f + pad) return true;
        if (Mathf.Abs(x - LayoutData.CourtSouthCx) < LayoutData.CourtSouthW / 2f + pad &&
            Mathf.Abs(z - LayoutData.CourtSouthCz) < LayoutData.CourtSouthD / 2f + pad) return true;
        if (Mathf.Abs(x - LayoutData.CourtEastCx) < LayoutData.CourtEastW / 2f + pad &&
            Mathf.Abs(z - LayoutData.CourtEastCz) < LayoutData.CourtEastD / 2f + pad) return true;
        return false;
    }

    static bool InsideWalkway(float x, float z)
    {
        return Mathf.Abs(x - LayoutData.WalkwayCx) < LayoutData.WalkwayW / 2f + 1f &&
            Mathf.Abs(z - LayoutData.WalkwayCz) < LayoutData.WalkwayD / 2f + 1f;
    }

    static void BuildTrees(Transform root)
    {
        Rng = new System.Random(12345);
        var treesGO = new GameObject("Trees");
        treesGO.transform.SetParent(root, false);
        var trunkMesh = SharedMeshFromShape(ShapeType.Cylinder, new Vector3(0.7f, 3f, 0.7f));
        var canopyMesh = SharedMeshFromShape(ShapeType.Sphere, new Vector3(4.4f, 4.4f, 4.4f));
        int placed = 0;
        // 各分区按面积配额撒树：北缘密林 300、东缘密林 200、东路金黄行道 60、西南草坪 150、池周 60、跑道北缘灌木 100、内庭小树 30
        var zones = new (Rect rect, int count, string leaf, float sMin, float sMax)[]
        {
            (new Rect(-210f, 140f, 420f, 70f), 300, "leaf", 0.9f, 1.5f),
            (new Rect(150f, -82f, 60f, 222f), 200, "leaf", 0.9f, 1.5f),
            (new Rect(150f, -82f, 12f, 222f), 60, "leafGold", 0.8f, 1.1f),
            (new Rect(-210f, -210f, 110f, 128f), 150, "leaf", 0.8f, 1.4f),
            (new Rect(50f, -82f, 60f, 50f), 60, "leaf", 0.7f, 1.2f),
            (new Rect(-160f, 60f, 110f, 20f), 100, "leafLight", 0.4f, 0.7f),
            (new Rect(-90f, 20f, 140f, 70f), 30, "leaf", 0.6f, 0.9f),
        };
        foreach (var zone in zones)
        {
            for (int i = 0; i < zone.count; i++)
            {
                float x = zone.rect.x + (float)Rng.NextDouble() * zone.rect.width;
                float z = zone.rect.y + (float)Rng.NextDouble() * zone.rect.height;
                if (InsideBuilding(x, z, 3f) || InsideRoad(x, z) || InsideCourt(x, z, 1f) || InsideWalkway(x, z)) continue;
                float s = zone.sMin + (float)Rng.NextDouble() * (zone.sMax - zone.sMin);
                PlaceTree(treesGO.transform, trunkMesh, canopyMesh, x, z, s, zone.leaf);
                placed++;
            }
        }
        Debug.Log($"[Campus] trees placed: {placed}");
    }

    static void BuildGrass(Transform root)
    {
        Rng = new System.Random(777);
        var verts = new List<Vector3>();
        var tris = new List<int>();
        var uvs = new List<Vector2>();
        int placed = 0;
        int guard = 0;
        float half = LayoutData.GroundSize / 2f;
        while (placed < LayoutData.GrassTufts && guard < LayoutData.GrassTufts * 20)
        {
            guard++;
            float x = (float)(Rng.NextDouble() * 2 - 1) * half;
            float z = (float)(Rng.NextDouble() * 2 - 1) * half;
            if (InsideBuilding(x, z, 2f) || InsideRoad(x, z) || InsideCourt(x, z, 1f) || InsideWalkway(x, z)) continue;
            if (InsideStadium(x, z, LayoutData.TrackRadius + 2f)) continue;
            float dx = x - LayoutData.PondCx, dz = z - LayoutData.PondCz;
            if ((dx * dx) / (30f * 30f) + (dz * dz) / (16f * 16f) < 1f) continue;
            if (Mathf.Abs(x - LayoutData.PlazaCx) < LayoutData.PlazaW / 2f + 2f &&
                Mathf.Abs(z - LayoutData.PlazaCz) < LayoutData.PlazaD / 2f + 2f) continue;
            float rot = (float)Rng.NextDouble() * Mathf.PI;
            float w = 0.55f, h = 0.75f;
            float c = Mathf.Cos(rot), s = Mathf.Sin(rot);
            for (int k = 0; k < 2; k++)
            {
                float a = rot + k * Mathf.PI / 2f;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                int b0 = verts.Count;
                verts.Add(new Vector3(x - ca * w / 2f, 0, z - sa * w / 2f));
                verts.Add(new Vector3(x + ca * w / 2f, 0, z + sa * w / 2f));
                verts.Add(new Vector3(x + ca * w / 2f, h, z + sa * w / 2f));
                verts.Add(new Vector3(x - ca * w / 2f, h, z - sa * w / 2f));
                tris.Add(b0); tris.Add(b0 + 1); tris.Add(b0 + 2);
                tris.Add(b0); tris.Add(b0 + 2); tris.Add(b0 + 3);
                uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(1, 0));
                uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(0, 1));
            }
            placed++;
        }
        var mesh = new Mesh();
        mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.SetUVs(0, uvs);
        mesh.RecalculateNormals();
        mesh.name = "GrassTufts";
        var go = new GameObject("Grass");
        go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var grassMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        grassMat.color = Hex("#4F5C2F");
        grassMat.SetFloat("_Smoothness", 0.95f);
        grassMat.SetFloat("_Cull", 0f); // 双面：交叉草片两面可见
        go.AddComponent<MeshRenderer>().sharedMaterial = grassMat;
        Debug.Log($"[Campus] grass tufts: {placed}, tris: {tris.Count / 3}");
    }

    // ---------------- 相机与光照 ----------------

    static Camera SetupCameraAndLight(Transform root)
    {
        // 太阳：正午偏南，影子朝北/西北
        var sunGO = new GameObject("Sun");
        sunGO.transform.SetParent(root, false);
        var sun = sunGO.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.96f, 0.88f);
        sun.intensity = 1.6f;
        sunGO.transform.rotation = Quaternion.Euler(52f, -18f, 0f);
        sun.shadows = LightShadows.Soft;
        sun.shadowResolution = LightShadowResolution.High;
        // 环境光：三向渐变
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = Hex("#BFD4E6");
        RenderSettings.ambientEquatorColor = Hex("#8A9A7A");
        RenderSettings.ambientGroundColor = Hex("#4A5A45");
        RenderSettings.ambientIntensity = 1f;
        RenderSettings.fog = false;
        // 航拍相机：南向偏东高空斜视，由南向北俯瞰
        var camGO = new GameObject("AerialCamera");
        camGO.transform.SetParent(root, false);
        var cam = camGO.AddComponent<Camera>();
        cam.transform.position = LayoutData.AerialCamPos;
        cam.transform.LookAt(LayoutData.AerialCamTarget);
        cam.fieldOfView = 50f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Hex("#A8C4D8");
        cam.nearClipPlane = 1f;
        cam.farClipPlane = 1200f;
        return cam;
    }

    // ---------------- 场景组装 / 截图 / 统计 / 构建 ----------------

    static string GetArg(string name, string fallback)
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == name) return args[i + 1];
        return fallback;
    }

    // 把运行时生成的贴图存为真实 PNG 资产再读回（直接挂在材质上的运行时 Texture2D 进场景文件不可靠）
    static Texture2D SaveAndLoadTexture(Texture2D tex, string assetPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(assetPath));
        File.WriteAllBytes(assetPath, tex.EncodeToPNG());
        AssetDatabase.ImportAsset(assetPath);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    [MenuItem("Campus/Build Campus Scene")]
    public static void BuildCampusScene()
    {
        EnsureURP();
        CreateMaterials();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var root = new GameObject("Campus").transform;
        BuildGround(root);
        BuildTrackAndField(root);
        BuildCourts(root);
        BuildRoads(root);
        BuildPlazaAndGate(root);
        BuildPond(root);
        BuildBuildings(root);
        BuildCorridors(root);
        BuildPavilion(root);
        BuildRoofDetails(root);
        BuildTrees(root);
        BuildGrass(root);
        var cam = SetupCameraAndLight(root);
        // 运行时主控制器（播放器启动时接线仿真/UI/天气/相机；编辑器截图时不运行）
        var mcGO = new GameObject("MainController");
        mcGO.transform.SetParent(root, false);
        mcGO.AddComponent<CampusVPP.MainController>();
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        Debug.Log("[Campus] scene saved to " + ScenePath);
        LogSceneStats();
    }

    [MenuItem("Campus/Render Aerial Screenshot")]
    public static void RenderAerialScreenshot()
    {
        if (!File.Exists(ScenePath)) BuildCampusScene();
        else EditorSceneManager.OpenScene(ScenePath);
        var camGO = GameObject.Find("Campus/AerialCamera");
        if (camGO == null) { Debug.LogError("[Campus] AerialCamera not found"); return; }
        var cam = camGO.GetComponent<Camera>();
        int w = int.Parse(GetArg("-screenshotWidth", ShotW.ToString()));
        int h = int.Parse(GetArg("-screenshotHeight", ShotH.ToString()));
        string dir = GetArg("-screenshotDir", Path.GetDirectoryName(ScreenshotPath));
        string outPath = Path.Combine(dir, "aerial.png");
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        cam.targetTexture = null;
        RenderTexture.active = null;
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(outPath, tex.EncodeToPNG());
        Debug.Log($"[Campus] screenshot saved to {outPath} ({w}x{h})");
    }

    public static void LogSceneStats()
    {
        long tris = 0;
        int gos = 0;
        foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
        {
            gos++;
            if (mf.sharedMesh != null) tris += mf.sharedMesh.triangles.Length / 3;
        }
        var stats = new
        {
            gameObjects = UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None).Length,
            meshFilters = gos,
            triangles = tris,
            unityVersion = Application.unityVersion,
        };
        string json = JsonUtility.ToJson(stats);
        File.WriteAllText("build-stats.json", json);
        Debug.Log("[Campus] stats: " + json);
    }

    [MenuItem("Campus/Build Windows Player")]
    public static void BuildWindowsPlayer()
    {
        BuildCampusScene();
        string location = GetArg("-customBuildPath", BuildExe);
        PlayerSettings.productName = "Campus VPP Unity";
        PlayerSettings.companyName = "Qiming Team";
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, ScriptingImplementation.Mono2x);
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        Directory.CreateDirectory(Path.GetDirectoryName(location));
        var options = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = location,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        };
        var report = BuildPipeline.BuildPlayer(options);
        Debug.Log($"[Campus] build result: {report.summary.result}, {report.summary.totalSize} bytes -> {location}");
        if (report.summary.result != BuildResult.Succeeded)
            throw new Exception("Windows player build failed: " + report.summary.result);
        LogSceneStats();
    }
}
