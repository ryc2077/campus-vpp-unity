// LayoutData.cs
// 校园布局数据表：来源是《参考图拆解与重建规格》v1 的 v6 勘误表（以标准 400m 跑道为尺子审计后的数）。
// 坐标系：Unity 世界坐标 x 向东、z 向北（与 Blender 的 x 东、y 北对应：Unity z = Blender y）。
// 单位：米。五翼的精确中心以 .blend 实测为准，见 CampusBuilder 的注释；本表先按规格填。
// 生成方式：本文件由脚本生成，手工改动会被覆盖。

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

    // 北侧楼群（自西向东）+ 东北两楼 + 宿舍。尺寸与中心均来自规格 v6 勘误表。
    public static readonly Building[] NorthAndEast = new Building[]
    {
        new Building { name = "艺体馆",   cx = -106f, cz = 120f, w = 100f, d = 16f, h = 12f, wall = "redwall", roof = "gymroof",  floors = 3 },
        new Building { name = "大美轩",   cx = -19f,  cz = 120f, w = 66f,  d = 13f, h = 13f, wall = "redwhite", roof = "lightroof", floors = 4 },
        new Building { name = "创造力中心塔", cx = 32f, cz = 114f, w = 28f, d = 28f, h = 32f, wall = "glass",   roof = "whitecap", floors = 8 },
        new Building { name = "大诚厅",   cx = 71f,   cz = 120f, w = 42f,  d = 14f, h = 13f, wall = "redwhite", roof = "lightroof", floors = 4 },
        new Building { name = "餐厅",     cx = 124f,  cz = 95f,  w = 60f,  d = 55f, h = 10f, wall = "white",   roof = "whiteroof", floors = 3 },
        new Building { name = "学术报告厅", cx = 124f, cz = 35f, w = 55f,  d = 50f, h = 12f, wall = "white",   roof = "pinkroof",  floors = 4 },
        new Building { name = "宿舍",     cx = 132f,  cz = -55f, w = 43f,  d = 15f, h = 13f, wall = "white",   roof = "darkroof",  floors = 4 },
    };

    // 中央教学群五翼：东西向条楼，统一 4 层，白墙+红柱+深灰顶。
    // 中心位置待 .blend 实测核对后回填（规格只给了好学→明德中心距约 93m、条间 y 距拉开约 1.66 倍）。
    // 以下为按 v6h 总览图目测的初值，CampusBuilder 生成后须与 .blend 提取结果比对。
    public static readonly Building[] Wings = new Building[]
    {
        new Building { name = "好学", cx = -45f, cz = 78f,  w = 88f, d = 17f, h = 13f, wall = "white", roof = "darkroof", floors = 4 },
        new Building { name = "立德", cx = -45f, cz = 52f,  w = 88f, d = 17f, h = 13f, wall = "white", roof = "darkroof", floors = 4 },
        new Building { name = "明德", cx = -45f, cz = 26f,  w = 88f, d = 17f, h = 13f, wall = "white", roof = "darkroof", floors = 4 },
        new Building { name = "启方", cx = 62f,  cz = 62f,  w = 88f, d = 17f, h = 13f, wall = "white", roof = "darkroof", floors = 4 },
        new Building { name = "励学", cx = 62f,  cz = 30f,  w = 88f, d = 17f, h = 13f, wall = "white", roof = "darkroof", floors = 4 },
    };

    // 跑道：体育场形，南北向长轴。中心 (-109, 18)，总长 176（直道 84 + 两端半圆 R46），宽 92，带宽 8。
    public const float TrackCx = -109f;
    public const float TrackCz = 18f;
    public const float TrackLength = 176f; // 南北
    public const float TrackWidth = 92f;   // 东西
    public const float TrackStraight = 84f;
    public const float TrackRadius = 46f;
    public const float TrackLaneWidth = 8f;

    // 道路：西/东 x=±165、北 y=140、南 y=-82，路宽 12。
    public const float RoadWestX = -165f;
    public const float RoadEastX = 165f;
    public const float RoadNorthZ = 140f;
    public const float RoadSouthZ = -82f;
    public const float RoadWidth = 12f;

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

    // 草坪分区：整块地面除建筑/道路/跑道/池塘/广场外的区域由 CampusBuilder 按排除法撒点。
    public const int GrassTufts = 12000;
    public const int TreeCount = 900;
}
