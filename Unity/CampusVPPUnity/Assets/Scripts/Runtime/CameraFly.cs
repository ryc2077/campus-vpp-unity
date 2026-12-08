// CameraFly.cs
// 轨道相机：Godot camera_rig.gd 的 Unity 移植（运行时脚本，不用 UnityEditor）。
// 坐标：Unity x 向东、z 向北、y 向上。Godot (x,y,z) -> Unity (x,y,-z)；
// 场景机位常量：target 的 z 取反，az 做南北镜像换算 az' = PI - az（见文件末尾的说明），
// el/dist 原样。实例轨道距离字段叫 OrbitDist（与静态机位 Dist 不重名）。
// 位置公式与 Godot 完全一致：
//   pos = target + dist * (cos(el)*sin(az), sin(el), cos(el)*cos(az))
// 飞行：强 ease-out 三次方 1-(1-u)^3，弧线 el +0.13、dist +26m，单段默认 1000ms；
// 用户拖动 / 滚轮即取消飞行。

using System;
using UnityEngine;

namespace CampusVPP
{
    public class CameraFly : MonoBehaviour
    {
        [Serializable]
        public struct CamGoal
        {
            public float Az, El, Dist;
            public Vector3 Target;
            public CamGoal(float az, float el, float dist, Vector3 target)
            {
                Az = az; El = el; Dist = dist; Target = target;
            }
        }

        // 场景限位（scenes.json 各场景的 limits，z 已取反、min/max 已对调）。
        [Serializable]
        public struct OrbitLimits
        {
            public float ElMin, ElMax, DistMin, DistMax;
            public bool HasTargetBox;
            public Vector3 TargetMin, TargetMax;
            public bool HasCameraBox;
            public Vector3 CameraMin, CameraMax;
        }

        // ---- 转录自 data/scenes.json（Godot target z 取反；az 做 PI-az 镜像；el/dist 原样）----
        // overview: Godot az 0.16, el 0.44, dist 380, target (-10, 2, -27)
        public static readonly CamGoal Overview =
            new CamGoal(2.9816f, 0.44f, 380f, new Vector3(-10f, 2f, 27f));
        // pv: Godot az 0.62, el 0.48, dist 30, target (-14, 15.5, -85.5)
        public static readonly CamGoal PV =
            new CamGoal(2.5216f, 0.48f, 30f, new Vector3(-14f, 15.5f, 85.5f));
        // storage: Godot az -0.15, el 0.4, dist 16, target (108, 2.6, 38)
        public static readonly CamGoal Storage =
            new CamGoal(3.2916f, 0.4f, 16f, new Vector3(108f, 2.6f, -38f));
        // classroom: Godot az 1.352, el 0.38, dist 5.5, target (-16, 0.8, -86.1)
        public static readonly CamGoal Classroom =
            new CamGoal(1.7896f, 0.38f, 5.5f, new Vector3(-16f, 0.8f, 86.1f));
        // classroom front（两段飞入的第一段）: Godot az 0.12, el 0.26, dist 38, target (-14, 8, -85.5)
        public static readonly CamGoal ClassroomFront =
            new CamGoal(3.0216f, 0.26f, 38f, new Vector3(-14f, 8f, 85.5f));
        // charge: Godot az 0.55, el 0.25, dist 15, target (44, 1.6, 76)
        public static readonly CamGoal Charge =
            new CamGoal(2.5916f, 0.25f, 15f, new Vector3(44f, 1.6f, -76f));
        // dist: Godot az 0.0, el 0.294, dist 3.45, target (125, 1.6, 33.7)
        public static readonly CamGoal Dist =
            new CamGoal(3.1416f, 0.294f, 3.45f, new Vector3(125f, 1.6f, -33.7f));
        // dist front（两段飞入的第一段）: Godot az 0.2, el 0.26, dist 26, target (125, 4, 38)
        public static readonly CamGoal DistFront =
            new CamGoal(2.9416f, 0.26f, 26f, new Vector3(125f, 4f, -38f));
        // 地下模式相机（main.gd UNDER_CAM）: Godot az 0.3, el 0.95, dist 320, target (0, -4, -30)
        public static readonly CamGoal Underground =
            new CamGoal(2.8416f, 0.95f, 320f, new Vector3(0f, -4f, 30f));

        // ---- 各场景限位（scenes.json limits，z 取反后 min/max 对调）----
        public static readonly OrbitLimits ChargeLimits = new OrbitLimits
        {
            ElMin = 0.08f, ElMax = 1.1f, DistMin = 12f, DistMax = 58f,
            HasTargetBox = true,
            TargetMin = new Vector3(24f, 0.8f, -96f), TargetMax = new Vector3(64f, 10f, -56f),
        };
        public static readonly OrbitLimits ClassroomLimits = new OrbitLimits
        {
            ElMin = 0.05f, ElMax = 0.9f, DistMin = 3.5f, DistMax = 8f,
            HasTargetBox = true,
            TargetMin = new Vector3(-18f, 0.7f, 83f), TargetMax = new Vector3(-10f, 2.8f, 88.5f),
            HasCameraBox = true,
            CameraMin = new Vector3(-18.2f, 0.7f, 82.1f), CameraMax = new Vector3(-9.8f, 3.2f, 88.5f),
        };
        public static readonly OrbitLimits DistLimits = new OrbitLimits
        {
            ElMin = 0.05f, ElMax = 0.9f, DistMin = 3f, DistMax = 8.5f,
            HasTargetBox = true,
            TargetMin = new Vector3(120f, 0.6f, -38.5f), TargetMax = new Vector3(130f, 3.0f, -33.4f),
            HasCameraBox = true,
            CameraMin = new Vector3(120.5f, 0.6f, -42f), CameraMax = new Vector3(129.5f, 4.0f, -34.2f),
        };
        public static readonly OrbitLimits PvLimits = new OrbitLimits
        {
            ElMin = 0.1f, ElMax = 1.15f, DistMin = 10f, DistMax = 48f,
            HasTargetBox = true,
            TargetMin = new Vector3(-40f, 12f, 70f), TargetMax = new Vector3(12f, 27f, 100f),
        };
        public static readonly OrbitLimits StorageLimits = new OrbitLimits
        {
            ElMin = 0.08f, ElMax = 1.15f, DistMin = 8f, DistMax = 36f,
            HasTargetBox = true,
            TargetMin = new Vector3(92f, 0.8f, -54f), TargetMax = new Vector3(124f, 9f, -22f),
        };

        // ---- 轨道状态（Godot camera_rig.gd 初始值，target z 已取反、az 已做 PI-az 镜像）----
        public float Az = 2.3616f;
        public float El = 0.55f;
        public float OrbitDist = 275f;
        public Vector3 Target = new Vector3(-6f, 2f, -4f);

        // Godot 的 reduced_motion / slowmo 原样保留（默认关闭）。
        public bool ReducedMotion = false;
        public float SlowMo = 1f;
        public bool AutoRotate = false;

        public event Action FlightFinished;

        const float DefaultElMin = 0.14f;
        const float DefaultElMax = 1.25f;
        const float DefaultDistMin = 95f;
        const float DefaultDistMax = 420f;
        const float ArcEl = 0.13f;
        const float ArcDist = 26f;

        bool _flying;
        float _flyStart; // Time.realtimeSinceStartup（秒）
        float _flyDur;   // 秒
        CamGoal _flyFrom;
        CamGoal _flyTo;
        bool _dragging;
        Vector3 _lastPointer;
        bool _limitsArmed;
        OrbitLimits _limits;
        bool _hasLimits;

        public bool IsFlying
        {
            get { return _flying; }
        }

        public void Setup(float az, float el, float dist, Vector3 target)
        {
            Az = az; El = el; OrbitDist = dist; Target = target;
            _flying = false;
            ApplyOrbit();
        }

        public void SetLimits(OrbitLimits limits)
        {
            _limits = limits;
            _hasLimits = true;
        }

        public void ClearLimits()
        {
            _hasLimits = false;
        }

        public void ArmLimits(bool armed)
        {
            _limitsArmed = armed;
        }

        public void CancelFlight()
        {
            _flying = false;
        }

        // 强 ease-out：1-(1-u)^3（Godot _ease_out_strong）。
        public static float EaseOutStrong(float u)
        {
            u = Mathf.Clamp01(u);
            return 1f - (1f - u) * (1f - u) * (1f - u);
        }

        static float ShortestAngleDelta(float to, float from)
        {
            return Mathf.Atan2(Mathf.Sin(to - from), Mathf.Cos(to - from));
        }

        public void FlyTo(CamGoal goal, float durMs = 1000f)
        {
            if (ReducedMotion)
            {
                SnapTo(goal);
                if (FlightFinished != null) FlightFinished();
                return;
            }
            _flyFrom = new CamGoal(Az, El, OrbitDist, Target);
            _flyTo = new CamGoal(
                Az + ShortestAngleDelta(goal.Az, Az), goal.El, goal.Dist, goal.Target);
            _flyStart = Time.realtimeSinceStartup;
            _flyDur = Mathf.Max(0.001f, durMs * 0.001f * SlowMo);
            _flying = true;
        }

        public void SnapTo(CamGoal goal)
        {
            Az = goal.Az; El = goal.El; OrbitDist = goal.Dist; Target = goal.Target;
            _flying = false;
            ApplyOrbit();
        }

        // 冻结帧检查用：把 from->to 的飞行在进度 u 处求值并直接落位（Godot apply_eased_between）。
        public void ApplyEasedBetween(CamGoal from, CamGoal to, float u)
        {
            float fe = EaseOutStrong(u);
            float arc = Mathf.Sin(fe * Mathf.PI);
            Az = from.Az + ShortestAngleDelta(to.Az, from.Az) * fe;
            El = from.El + (to.El - from.El) * fe + arc * ArcEl;
            OrbitDist = from.Dist + (to.Dist - from.Dist) * fe + arc * ArcDist;
            Target = Vector3.Lerp(from.Target, to.Target, fe);
            _flying = false;
            ApplyOrbit();
        }

        void ClampOrbit()
        {
            float elMin = DefaultElMin, elMax = DefaultElMax;
            float dMin = DefaultDistMin, dMax = DefaultDistMax;
            if (_hasLimits)
            {
                elMin = _limits.ElMin; elMax = _limits.ElMax;
                dMin = _limits.DistMin; dMax = _limits.DistMax;
            }
            El = Mathf.Clamp(El, elMin, elMax);
            OrbitDist = Mathf.Clamp(OrbitDist, dMin, dMax);
            if (_hasLimits && _limits.HasTargetBox)
            {
                Target.x = Mathf.Clamp(Target.x, _limits.TargetMin.x, _limits.TargetMax.x);
                Target.y = Mathf.Clamp(Target.y, _limits.TargetMin.y, _limits.TargetMax.y);
                Target.z = Mathf.Clamp(Target.z, _limits.TargetMin.z, _limits.TargetMax.z);
            }
        }

        void ApplyOrbit()
        {
            Vector3 pos = new Vector3(
                Target.x + OrbitDist * Mathf.Cos(El) * Mathf.Sin(Az),
                Target.y + OrbitDist * Mathf.Sin(El),
                Target.z + OrbitDist * Mathf.Cos(El) * Mathf.Cos(Az));
            if (_limitsArmed && _hasLimits && _limits.HasCameraBox)
            {
                pos.x = Mathf.Clamp(pos.x, _limits.CameraMin.x, _limits.CameraMax.x);
                pos.y = Mathf.Clamp(pos.y, _limits.CameraMin.y, _limits.CameraMax.y);
                pos.z = Mathf.Clamp(pos.z, _limits.CameraMin.z, _limits.CameraMax.z);
            }
            transform.position = pos;
            transform.LookAt(Target, Vector3.up);
        }

        void Update()
        {
            if (AutoRotate && !_flying)
                Az -= Time.deltaTime * 0.12f; // 镜像帧：Godot az+= 时方位角减小，Unity 镜像帧须 az-= 才同向。

            if (_flying)
            {
                float u = Mathf.Clamp01((Time.realtimeSinceStartup - _flyStart) / _flyDur);
                float fe = EaseOutStrong(u);
                float arc = Mathf.Sin(fe * Mathf.PI);
                Az = _flyFrom.Az + (_flyTo.Az - _flyFrom.Az) * fe;
                El = _flyFrom.El + (_flyTo.El - _flyFrom.El) * fe + arc * ArcEl;
                OrbitDist = _flyFrom.Dist + (_flyTo.Dist - _flyFrom.Dist) * fe + arc * ArcDist;
                Target = Vector3.Lerp(_flyFrom.Target, _flyTo.Target, fe);
                if (u >= 1f)
                {
                    _flying = false;
                    if (FlightFinished != null) FlightFinished();
                }
            }
            else if (_limitsArmed)
            {
                ClampOrbit();
            }

            HandleInput();
            ApplyOrbit();
        }

        void HandleInput()
        {
            // 滚轮缩放：Godot 滚轮下 dist *= 1.09、滚轮上 *= 0.91，随后钳制 30–900；
            // 拖动 / 滚轮都取消飞行。
            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.0001f)
            {
                CancelFlight();
                OrbitDist = Mathf.Clamp(OrbitDist * Mathf.Pow(1.09f, -scroll), 30f, 900f);
                if (_limitsArmed) ClampOrbit();
            }

            if (Input.GetMouseButtonDown(0))
            {
                _dragging = true;
                CancelFlight();
                _lastPointer = Input.mousePosition;
            }
            else if (Input.GetMouseButtonUp(0))
            {
                _dragging = false;
            }

            if (_dragging && Input.GetMouseButton(0))
            {
                Vector3 p = Input.mousePosition;
                Vector2 d = new Vector2(p.x - _lastPointer.x, p.y - _lastPointer.y);
                _lastPointer = p;
                // 镜像帧：Godot 右拖 az-=、方位角增大（顺时针绕）；Unity 镜像帧须 az+= 才同向。
                Az += d.x * 0.006f;
                // Godot 屏坐标 y 向下为正（el += dy*0.004）；Unity mousePosition y 向上为正，
                // 故此处取反号后与 Godot 行为一致：向下拖 -> el 增大。
                float elMin = _hasLimits ? _limits.ElMin : DefaultElMin;
                float elMax = _hasLimits ? _limits.ElMax : DefaultElMax;
                El = Mathf.Clamp(El - d.y * 0.004f, elMin, elMax);
            }
        }
    }
}

// 注意（az 取向，已修正）：
// Godot 里 +z 朝南，相机偏移 (sin az, cos az) 以南为基准；Unity +z 朝北。
// 只把 target z 取反、az 不变时，相机实际落在目标北侧、朝南看——与 Godot
// 总览（相机在南侧高空、朝北看）呈南北镜像。本文件已把全部机位常量与初始 az
// 换成 az' = PI - az：(sin az', cos az') = (sin az, -cos az)，x 偏移不变、
// z 偏移取反，相机落回与 Godot 同一侧。拖动/自动旋转的符号也已按镜像帧反号
// （右拖 Az+=、AutoRotate Az-=），保证绕行方向与 Godot 一致。
// 验算（总览）：Unity 相机 = (-10,2,27) + 380*(cos0.44*sin2.9816, sin0.44, cos0.44*cos2.9816)
//   ≈ (44.7, 164, -312.6)，即目标南侧高空朝北看，与 .blend 航拍机位 (60,205,-400) 同侧。
