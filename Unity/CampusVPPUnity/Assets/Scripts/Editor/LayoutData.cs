// LayoutData.cs
// 布局数据表：2026-12-08 以 .blend（v6h）只读实测回填，见 /tmp/campus-layout.json。
// 坐标系：Unity 世界坐标 x 向东、z 向北（与 Blender 的 x 东、y 北对应：Unity z = Blender y）。
// 单位：米。本文件手工维护（.blend 实测为准），不要用脚本覆盖。

using System;
using UnityEngine;

public static class LayoutData
{
    public const float GroundSize = 420f; // 地面 420x420

    [Serializable]
    public struct Building
    {
        public string name;
        public float cx, cz;   // 中心（x 东，z 北）
        public float w, d;     // 东西宽、南北深
        public float h;        // 高
        public string wall;    // 墙色 key
        public string roof;    // 屋顶色 key
        public int floors;
    }

    // 北侧楼群（自西向东）+ 东北两楼 + 宿舍 + 附属小楼。尺寸与中心均为 .blend 实测（v6h）。
    public static readonly Building[] NorthAndEast = new Building[]
    {
        new Building { name = "艺体馆",   cx = -106f, cz = 120f, w = 100f, d = 16f, h = 11f, wall = "redwall", roof = "gymroof",  floors = 3 },
        new Building { name = "大美轩",   cx = -19f,  cz = 120f, w = 66f,  d = 13f, h = 14f, wall = "redwhite", roof = "lightroof", floors = 4 },
        new Building { name = "大美轩南翼", cx = -19f, cz = 104f, w = 28f, d = 10f, h = 13f, wall = "redwhite", roof = "lightroof", floors = 4 },
        new Building { name = "创造力中心塔", cx = 32f, cz = 114f, w = 28f, d = 28f, h = 32f, wall = "glass",   roof = "whitecap", floors = 8 },
        new Building { name = "塔楼南附楼", cx = 72f, cz = 80f,  w = 24f,  d = 12f, h = 11f, wall = "white",   roof = "darkroof", floors = 3 },
        new Building { name = "大诚厅",   cx = 71f,   cz = 120f, w = 42f,  d = 14f, h = 14f, wall = "redwhite", roof = "lightroof", floors = 4 },
        new Building { name = "餐厅",     cx = 124f,  cz = 105f, w = 60f,  d = 55f, h = 11f, wall = "white",   roof = "whiteroof", floors = 3 },
        new Building { name = "学术报告厅", cx = 124f, cz = 50f,  w = 55f,  d = 50f, h = 14f, wall = "white",   roof = "pinkroof",  floors = 4 },
        new Building { name = "宿舍",     cx = 132f,  cz = -55f, w = 43f,  d = 15f, h = 14f, wall = "white",   roof = "darkroof",  floors = 4 },
        new Building { name = "连廊低翼", cx = 41f,   cz = -3.8f, w = 10f, d = 20.5f, h = 10f, wall = "white", roof = "darkroof", floors = 3 },
    };

    // 中央教学群五翼：东西向条楼，统一 4 层，白墙+红柱+深灰顶。
    // 中心与尺寸均为 .blend 实测（v6h，s3_wing_* 空对象 + 两端端墙）：
    // 三翼在 x=-14 一线（东西跨度 -58..30，宽 88m），两翼在 x=80 一线（36..124）。
    public static readonly Building[] Wings = new Building[]
    {
        new Building { name = "好学", cx = -14f, cz = 85.5f,  w = 88f, d = 17.2f, h = 14f, wall = "white", roof = "darkroof", floors = 4 },
        new Building { name = "立德", cx = -14f, cz = 35.5f,  w = 88f, d = 17.2f, h = 14f, wall = "white", roof = "darkroof", floors = 4 },
        new Building { name = "明德", cx = -14f, cz = -7.5f,  w = 88f, d = 17.2f, h = 14f, wall = "white", roof = "darkroof", floors = 4 },
        new Building { name = "启方", cx = 80f,  cz = 15f,    w = 88f, d = 17.2f, h = 14f, wall = "white", roof = "darkroof", floors = 4 },
        new Building { name = "励学", cx = 80f,  cz = -22.5f, w = 88f, d = 17.2f, h = 14f, wall = "white", roof = "darkroof", floors = 4 },
    };

    // 跑道：体育场形，南北向长轴。中心 (-109, 18)，总长 176（直道 84 + 两端半圆 R46），宽 92，带宽 8。
    public const float TrackCx = -109f;
    public const float TrackCz = 18f;
    public const float TrackLength = 176f; // 南北
    public const float TrackWidth = 92f;   // 东西
    public const float TrackStraight = 84f;
    public const float TrackRadius = 46f;
    public const float TrackLaneWidth = 8f;

    // 道路：西/东 x=±165（宽 10、长 222、中心 y=29）、北 y=140（宽 8、长 330）、南 y=-82（宽 14、长 330）。均为 .blend 实测。
    public const float RoadWestX = -165f;
    public const float RoadEastX = 165f;
    public const float RoadNorthZ = 140f;
    public const float RoadSouthZ = -82f;
    public const float RoadWidth = 10f;       // 东西路宽
    public const float RoadNorthWidth = 8f;   // 北路宽
    public const float RoadSouthWidth = 14f;  // 南路宽
    public const float RoadEastWestLength = 222f;
    public const float RoadEastWestCenterZ = 29f;
    public const float RoadNorthSouthLength = 330f;

    // 篮球场：北场 (-14,60.5) 88×33、南场 (-14,14) 88×26、东场 (85,-3.8) 78×20.5（.blend 实测）。
    public const float CourtNorthCx = -14f;
    public const float CourtNorthCz = 60.5f;
    public const float CourtNorthW = 88f;
    public const float CourtNorthD = 33f;
    public const float CourtSouthCx = -14f;
    public const float CourtSouthCz = 14f;
    public const float CourtSouthW = 88f;
    public const float CourtSouthD = 26f;
    public const float CourtEastCx = 85f;
    public const float CourtEastCz = -3.8f;
    public const float CourtEastW = 78f;
    public const float CourtEastD = 20.5f;

    // 航拍相机：.blend 内 S3_Cam_Aerial 实测（Blender 坐标 (60,-400,205)，目标 (-10,27,0)），已转 Unity 坐标。
    public static readonly Vector3 AerialCamPos = new Vector3(60f, 205f, -400f);
    public static readonly Vector3 AerialCamTarget = new Vector3(-10f, 0f, 27f);

    // 校门广场：约 88×36，中心 (0,-55)；门房 y=-71；黄牌 (38,-55)。
    public const float PlazaCx = 0f;
    public const float PlazaCz = -55f;
    public const float PlazaW = 88f;
    public const float PlazaD = 36f;
    public const float GatehouseZ = -71f;
    public const float YellowSignX = 38f;
    public const float YellowSignZ = -55f;

    // 池塘：肾形水面约 54×26，中心 (77,-58)；石岸放大 1.18 倍。
    public const float PondCx = 77f;
    public const float PondCz = -58f;
    public const float PondW = 54f;
    public const float PondD = 26f;
    public const float PondBankScale = 1.18f;

    // 树带分区（x/z 矩形，Unity 世界坐标）：北缘密林、东缘密林、东路金黄行道树、西南草坪树丛、池周树木。
    public static readonly Rect[] TreeBelts = new Rect[]
    {
        new Rect(-210f, 140f, 420f, 70f),   // 北缘密林带（北路以北）
        new Rect(150f, -82f, 60f, 222f),    // 东缘密林带（东路以东）
        new Rect(150f, -82f, 12f, 222f),    // 东路金黄行道树（沿东路）
        new Rect(-210f, -210f, 110f, 128f), // 西南草坪树丛
        new Rect(50f, -82f, 60f, 50f),      // 池塘周边
    };

    // 南北向步道 s3_walkway：中心 (33,31.5)，6×125（y -31~94），教学东西组之间的步行道（.blend 实测）。
    public const float WalkwayCx = 33f;
    public const float WalkwayCz = 31.5f;
    public const float WalkwayW = 6f;
    public const float WalkwayD = 125f;

    // 草坪分区：整块地面除建筑/道路/跑道/池塘/广场外的区域由 CampusBuilder 按排除法撒点。
    public const int GrassTufts = 12000;
    public const int TreeCount = 900;
}
