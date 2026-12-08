// UnityEngine 桩：仅供本地编译检查（dotnet build），不代表真实 Unity API 行为。
// 目标是拦住拼写错误、缺失 using、签名不匹配；数值/运行时行为一律以 Unity 编辑器与 CI 构建为准。
using System;
using System.Collections.Generic;

namespace UnityEngine
{
    public class Object
    {
        public string name;
        public static void Destroy(Object obj) { }
        public static void DestroyImmediate(Object obj) { }
        public static void DontDestroyOnLoad(Object obj) { }
        public static T Instantiate<T>(T original) where T : Object => original;
        public static GameObject Instantiate(GameObject original) => original;
        public static T[] FindObjectsOfType<T>() where T : Object => new T[0];
        public static T[] FindObjectsByType<T>(FindObjectsSortMode sortMode) where T : Object => new T[0];
        public static T FindFirstObjectByType<T>() where T : Object => null;
        public static T FindAnyObjectByType<T>() where T : Object => null;
        public static Object FindObjectOfType(Type type) => null;
        public static implicit operator bool(Object o) => o != null;
    }

    public enum FindObjectsSortMode { None, InstanceID }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform;
        public T GetComponent<T>() where T : Component => null;
        public T GetComponentInChildren<T>() where T : Component => null;
        public T[] GetComponentsInChildren<T>() where T : Component => new T[0];
        public bool TryGetComponent<T>(out T c) where T : Component { c = null; return false; }
    }

    public class Behaviour : Component
    {
        public bool enabled = true;
    }

    public class MonoBehaviour : Behaviour
    {
        public Coroutine StartCoroutine(System.Collections.IEnumerator routine) => null;
        public void StopCoroutine(Coroutine c) { }
        public void StopAllCoroutines() { }
        public void Invoke(string methodName, float time) { }
        public void CancelInvoke() { }
        public bool IsInvoking() => false;
    }

    public class Coroutine { }
    public class WaitForSeconds { public WaitForSeconds(float s) { } }
    public class WaitForEndOfFrame { }
    public class WaitForFixedUpdate { }

    public enum PrimitiveType { Sphere, Capsule, Cylinder, Cube, Plane, Quad }

    public class Collider : Component { }

    public class GameObject : Object
    {
        public Transform transform;
        public bool activeSelf = true;
        public int layer;
        public string tag;
        public GameObject() { transform = new Transform { gameObject = this }; }
        public GameObject(string name) : this() { this.name = name; }
        public GameObject(string name, params Type[] components) : this(name) { }
        public T AddComponent<T>() where T : Component, new()
        {
            var c = new T();
            c.gameObject = this;
            c.transform = transform;
            return c;
        }
        public Component AddComponent(Type t) => null;
        public T GetComponent<T>() where T : Component => null;
        public T GetComponentInChildren<T>() where T : Component => null;
        public void SetActive(bool v) { activeSelf = v; }
        public static GameObject Find(string name) => null;
        public static GameObject FindWithTag(string tag) => null;
        public static GameObject CreatePrimitive(PrimitiveType type) => new GameObject(type.ToString());
    }

    public class Transform : Component
    {
        public Vector3 position;
        public Vector3 localPosition;
        public Quaternion rotation;
        public Quaternion localRotation;
        public Vector3 eulerAngles;
        public Vector3 localEulerAngles;
        public Vector3 localScale = Vector3.one;
        public Vector3 lossyScale = Vector3.one;
        public Transform parent;
        public int childCount;
        public Vector3 forward => Vector3.forward;
        public Vector3 right => Vector3.right;
        public Vector3 up => Vector3.up;
        public void SetParent(Transform p) { parent = p; }
        public void SetParent(Transform p, bool worldPositionStays) { parent = p; }
        public Transform Find(string name) => null;
        public Transform GetChild(int i) => null;
        public void LookAt(Vector3 target) { }
        public void LookAt(Transform target) { }
        public void LookAt(Vector3 target, Vector3 worldUp) { }
        public void Rotate(Vector3 eulers) { }
        public void Rotate(float xAngle, float yAngle, float zAngle) { }
        public void Translate(Vector3 t) { }
        public void SetAsFirstSibling() { }
        public void SetAsLastSibling() { }
        public System.Collections.IEnumerator GetEnumerator() => null;
    }

    public class RectTransform : Transform
    {
        public Vector2 anchoredPosition;
        public Vector2 sizeDelta;
        public Vector2 anchorMin;
        public Vector2 anchorMax;
        public Vector2 pivot;
        public Vector2 offsetMin;
        public Vector2 offsetMax;
        public Rect rect => new Rect(0, 0, 0, 0);
        public void SetSizeWithCurrentAnchors(RectTransform.Axis axis, float size) { }
        public enum Axis { Horizontal, Vertical }
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero => new Vector2(0, 0);
        public static Vector2 one => new Vector2(1, 1);
        public static Vector2 up => new Vector2(0, 1);
        public static Vector2 down => new Vector2(0, -1);
        public static Vector2 left => new Vector2(-1, 0);
        public static Vector2 right => new Vector2(1, 0);
        public float magnitude => (float)Math.Sqrt(x * x + y * y);
        public Vector2 normalized => magnitude > 0 ? this / magnitude : zero;
        public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
        public static Vector2 operator *(Vector2 a, float d) => new Vector2(a.x * d, a.y * d);
        public static Vector2 operator /(Vector2 a, float d) => new Vector2(a.x / d, a.y / d);
        public static bool operator ==(Vector2 a, Vector2 b) => a.x == b.x && a.y == b.y;
        public static bool operator !=(Vector2 a, Vector2 b) => !(a == b);
        public override bool Equals(object o) => o is Vector2 v && this == v;
        public override int GetHashCode() => x.GetHashCode() ^ y.GetHashCode();
        public static float Distance(Vector2 a, Vector2 b) => (a - b).magnitude;
        public static Vector2 Lerp(Vector2 a, Vector2 b, float t) => a + (b - a) * t;
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public Vector3(float x, float y) : this(x, y, 0) { }
        public static Vector3 zero => new Vector3(0, 0, 0);
        public static Vector3 one => new Vector3(1, 1, 1);
        public static Vector3 up => new Vector3(0, 1, 0);
        public static Vector3 down => new Vector3(0, -1, 0);
        public static Vector3 left => new Vector3(-1, 0, 0);
        public static Vector3 right => new Vector3(1, 0, 0);
        public static Vector3 forward => new Vector3(0, 0, 1);
        public static Vector3 back => new Vector3(0, 0, -1);
        public float magnitude => (float)Math.Sqrt(x * x + y * y + z * z);
        public float sqrMagnitude => x * x + y * y + z * z;
        public Vector3 normalized => magnitude > 0 ? this / magnitude : zero;
        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator -(Vector3 a) => new Vector3(-a.x, -a.y, -a.z);
        public static Vector3 operator *(Vector3 a, float d) => new Vector3(a.x * d, a.y * d, a.z * d);
        public static Vector3 operator *(float d, Vector3 a) => a * d;
        public static Vector3 operator /(Vector3 a, float d) => new Vector3(a.x / d, a.y / d, a.z / d);
        public static bool operator ==(Vector3 a, Vector3 b) => a.x == b.x && a.y == b.y && a.z == b.z;
        public static bool operator !=(Vector3 a, Vector3 b) => !(a == b);
        public override bool Equals(object o) => o is Vector3 v && this == v;
        public override int GetHashCode() => x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode();
        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b - a) * t;
        public static Vector3 Cross(Vector3 a, Vector3 b) => new Vector3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static Vector3 Normalize(Vector3 v) => v.normalized;
        public static Vector3 ClampMagnitude(Vector3 v, float maxLength) => v.magnitude > maxLength ? v.normalized * maxLength : v;
        public static Vector3 MoveTowards(Vector3 c, Vector3 t, float d) => c;
        public static Vector3 Scale(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
    }

    public struct Vector4
    {
        public float x, y, z, w;
        public Vector4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Vector4 zero => new Vector4(0, 0, 0, 0);
    }

    public struct Quaternion
    {
        public float x, y, z, w;
        public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Quaternion identity => new Quaternion(0, 0, 0, 1);
        public static Quaternion Euler(float x, float y, float z) => identity;
        public static Quaternion Euler(Vector3 e) => identity;
        public static Quaternion LookRotation(Vector3 f) => identity;
        public static Quaternion LookRotation(Vector3 f, Vector3 up) => identity;
        public static Quaternion FromToRotation(Vector3 from, Vector3 to) => identity;
        public static Vector3 operator *(Quaternion q, Vector3 v) => v;
        public Vector3 eulerAngles => Vector3.zero;
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b) : this(r, g, b, 1f) { }
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color white => new Color(1, 1, 1);
        public static Color black => new Color(0, 0, 0);
        public static Color clear => new Color(0, 0, 0, 0);
        public static Color red => new Color(1, 0, 0);
        public static Color green => new Color(0, 1, 0);
        public static Color blue => new Color(0, 0, 1);
        public static Color yellow => new Color(1, 1, 0);
        public static Color gray => new Color(0.5f, 0.5f, 0.5f);
        public static Color grey => gray;
        public static Color cyan => new Color(0, 1, 1);
        public static Color magenta => new Color(1, 0, 1);
        public static Color Lerp(Color a, Color b, float t) => new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t);
        public static Color HSVToRGB(float h, float s, float v) => new Color(v, v, v);
        public static bool operator ==(Color a, Color b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
        public static bool operator !=(Color a, Color b) => !(a == b);
        public static Color operator *(Color a, float d) => new Color(a.r * d, a.g * d, a.b * d, a.a);
        public static Color operator *(float d, Color a) => a * d;
        public override bool Equals(object o) => o is Color c && this == c;
        public override int GetHashCode() => r.GetHashCode() ^ g.GetHashCode() ^ b.GetHashCode() ^ a.GetHashCode();
    }

    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static implicit operator Color(Color32 c) => new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f);
        public static implicit operator Color32(Color c) => new Color32((byte)(c.r * 255), (byte)(c.g * 255), (byte)(c.b * 255), (byte)(c.a * 255));
    }

    public static class ColorUtility
    {
        public static bool TryParseHtmlString(string html, out Color color) { color = Color.white; return true; }
    }

    public struct Rect
    {
        public float x, y, width, height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public float xMin => x;
        public float xMax => x + width;
        public float yMin => y;
        public float yMax => y + height;
        public Vector2 center => new Vector2(x + width / 2f, y + height / 2f);
        public Vector2 size => new Vector2(width, height);
        public bool Contains(Vector2 p) => p.x >= xMin && p.x <= xMax && p.y >= yMin && p.y <= yMax;
    }

    public struct Bounds
    {
        public Vector3 center;
        public Vector3 size;
        public Bounds(Vector3 c, Vector3 s) { center = c; size = s; }
        public Vector3 min => center - size / 2f;
        public Vector3 max => center + size / 2f;
    }

    public static class Mathf
    {
        public const float PI = (float)Math.PI;
        public const float Infinity = float.PositiveInfinity;
        public const float NegativeInfinity = float.NegativeInfinity;
        public const float Deg2Rad = PI / 180f;
        public const float Rad2Deg = 180f / PI;
        public static float Abs(float f) => Math.Abs(f);
        public static int Abs(int v) => Math.Abs(v);
        public static float Sin(float f) => (float)Math.Sin(f);
        public static float Cos(float f) => (float)Math.Cos(f);
        public static float Tan(float f) => (float)Math.Tan(f);
        public static float Asin(float f) => (float)Math.Asin(f);
        public static float Acos(float f) => (float)Math.Acos(f);
        public static float Atan(float f) => (float)Math.Atan(f);
        public static float Atan2(float y, float x) => (float)Math.Atan2(y, x);
        public static float Sqrt(float f) => (float)Math.Sqrt(f);
        public static float Pow(float f, float p) => (float)Math.Pow(f, p);
        public static float Exp(float f) => (float)Math.Exp(f);
        public static float Log(float f) => (float)Math.Log(f);
        public static float Log10(float f) => (float)Math.Log10(f);
        public static float Floor(float f) => (float)Math.Floor(f);
        public static int FloorToInt(float f) => (int)Math.Floor(f);
        public static float Ceil(float f) => (float)Math.Ceiling(f);
        public static int CeilToInt(float f) => (int)Math.Ceiling(f);
        public static float Round(float f) => (float)Math.Round(f);
        public static int RoundToInt(float f) => (int)Math.Round(f);
        public static float Clamp(float v, float min, float max) => Math.Max(min, Math.Min(max, v));
        public static int Clamp(int v, int min, int max) => Math.Max(min, Math.Min(max, v));
        public static float Clamp01(float v) => Clamp(v, 0f, 1f);
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float LerpUnclamped(float a, float b, float t) => a + (b - a) * t;
        public static float LerpAngle(float a, float b, float t) => Lerp(a, b, t);
        public static float Max(float a, float b) => Math.Max(a, b);
        public static int Max(int a, int b) => Math.Max(a, b);
        public static float Min(float a, float b) => Math.Min(a, b);
        public static int Min(int a, int b) => Math.Min(a, b);
        public static float Sign(float f) => Math.Sign(f);
        public static bool Approximately(float a, float b) => Math.Abs(a - b) < 1e-6f;
        public static float MoveTowards(float c, float t, float d) => c < t ? Math.Min(c + d, t) : Math.Max(c - d, t);
        public static float Repeat(float t, float l) => t - (float)Math.Floor(t / l) * l;
        public static float PingPong(float t, float l) => l - Math.Abs(Repeat(t, l * 2f) - l);
        public static float SmoothStep(float from, float to, float t) => Lerp(from, to, Clamp01(t));
        public static float PerlinNoise(float x, float y) => 0.5f;
    }

    public static class Random
    {
        public static float value => 0.5f;
        public static Vector3 insideUnitSphere => Vector3.zero;
        public static float Range(float min, float max) => min;
        public static int Range(int min, int max) => min;
    }

    public static class Time
    {
        public static float deltaTime => 0.016f;
        public static float time => 0f;
        public static float fixedDeltaTime => 0.02f;
        public static float timeScale = 1f;
        public static int frameCount => 0;
        public static float realtimeSinceStartup => 0f;
        public static float unscaledDeltaTime => 0.016f;
    }

    public static class Debug
    {
        public static void Log(object m) { }
        public static void LogWarning(object m) { }
        public static void LogError(object m) { }
        public static void LogFormat(string f, params object[] a) { }
        public static void Assert(bool c) { }
        public static void Assert(bool c, string m) { }
        public static void DrawLine(Vector3 a, Vector3 b) { }
        public static void DrawLine(Vector3 a, Vector3 b, Color c) { }
    }

    public enum RuntimePlatform { OSXEditor, OSXPlayer, WindowsPlayer, WindowsEditor, IPhonePlayer, Android, LinuxPlayer, LinuxEditor, WebGLPlayer, WindowsServer, OSXServer, LinuxServer }

    public static class Application
    {
        public static string persistentDataPath => "/tmp";
        public static string dataPath => "/tmp";
        public static string streamingAssetsPath => "/tmp";
        public static string unityVersion => "6000.3.30f1";
        public static int targetFrameRate = -1;
        public static bool isPlaying => true;
        public static bool isEditor => false;
        public static string version => "1.0";
        public static RuntimePlatform platform => RuntimePlatform.WindowsPlayer;
        public static void Quit() { }
        public static void OpenURL(string url) { }
    }

    public static class Screen
    {
        public static int width => 1280;
        public static int height => 720;
        public static bool fullScreen;
        public static float dpi => 96f;
    }

    public enum GraphicsDeviceType { Direct3D11, Direct3D12, Metal, OpenGLCore, Vulkan, Software, OpenGLES3, PlayStation4, XboxOne, Switch }

    public static class SystemInfo
    {
        public static string graphicsDeviceName => "Stub GPU";
        public static GraphicsDeviceType graphicsDeviceType => GraphicsDeviceType.Direct3D11;
        public static string operatingSystem => "Windows";
        public static string processorType => "Stub CPU";
        public static int systemMemorySize => 16384;
        public static int graphicsMemorySize => 4096;
        public static bool supportsShadows => true;
        public static string deviceModel => "Stub";
    }

    public static class PlayerPrefs
    {
        public static string GetString(string k, string d = "") => d;
        public static void SetString(string k, string v) { }
        public static int GetInt(string k, int d = 0) => d;
        public static void SetInt(string k, int v) { }
        public static float GetFloat(string k, float d = 0f) => d;
        public static void SetFloat(string k, float v) { }
        public static bool HasKey(string k) => false;
        public static void DeleteKey(string k) { }
        public static void DeleteAll() { }
        public static void Save() { }
    }

    public enum FogMode { Linear, Exponential, ExponentialSquared }

    public static class RenderSettings
    {
        public static bool fog;
        public static FogMode fogMode;
        public static Color fogColor = Color.white;
        public static float fogDensity;
        public static float fogStartDistance;
        public static float fogEndDistance;
        public static Color backgroundColor = Color.black;
        public static Material skybox;
        public static UnityEngine.Rendering.AmbientMode ambientMode;
        public static Color ambientSkyColor = Color.white;
        public static Color ambientEquatorColor = Color.gray;
        public static Color ambientGroundColor = Color.black;
        public static float ambientIntensity = 1f;
        public static Color ambientLight = Color.white;
        public static Light sun;
    }

    public enum AnisotropicFiltering { Disable, Enable, ForceEnable }

    public static class QualitySettings
    {
        public static int antiAliasing;
        public static int vSyncCount;
        public static int pixelLightCount;
        public static bool softParticles;
        public static int masterTextureLimit;
        public static AnisotropicFiltering anisotropicFiltering;
        public static UnityEngine.Rendering.RenderPipelineAsset renderPipeline;
    }

    public enum LightType { Spot, Directional, Point, Area, Rectangle, Disc }
    public enum LightShadows { None, Hard, Soft }
    public enum LightShadowResolution { Low, Medium, High, VeryHigh }
    public enum ShadowCastingMode { Off, On, TwoSided, ShadowsOnly }
    public enum CameraClearFlags { Skybox, Color, SolidColor, Depth, Nothing }

    public class Light : Behaviour
    {
        public LightType type;
        public Color color = Color.white;
        public float intensity = 1f;
        public float range;
        public float spotAngle;
        public LightShadows shadows;
        public float shadowStrength = 1f;
        public LightShadowResolution shadowResolution = LightShadowResolution.High;
        public float shadowBias;
        public float shadowNormalBias;
        public float shadowNearPlane;
        public int cullingMask = -1;
    }

    public class Camera : Behaviour
    {
        public static Camera main => null;
        public float fieldOfView = 60f;
        public float nearClipPlane = 0.3f;
        public float farClipPlane = 1000f;
        public CameraClearFlags clearFlags;
        public Color backgroundColor = Color.black;
        public RenderTexture targetTexture;
        public float aspect = 16f / 9f;
        public bool orthographic;
        public float orthographicSize = 5f;
        public int pixelWidth => 1280;
        public int pixelHeight => 720;
        public int cullingMask = -1;
        public int depth;
        public void Render() { }
        public Vector3 WorldToScreenPoint(Vector3 p) => p;
        public Vector3 ScreenToWorldPoint(Vector3 p) => p;
        public Vector3 WorldToViewportPoint(Vector3 p) => p;
    }

    public enum TextureFormat { RGB24, RGBA32, ARGB32, R16, Alpha8, RGB565, DXT1, DXT5 }
    public enum FilterMode { Point, Bilinear, Trilinear }
    public enum TextureWrapMode { Repeat, Clamp, Mirror, MirrorOnce }

    public class Texture : Object
    {
        public int width;
        public int height;
        public FilterMode filterMode;
        public TextureWrapMode wrapMode;
    }

    public class Texture2D : Texture
    {
        public Texture2D(int w, int h) { width = w; height = h; }
        public Texture2D(int w, int h, TextureFormat f, bool mip) { width = w; height = h; }
        public void SetPixel(int x, int y, Color c) { }
        public void SetPixels(Color[] c) { }
        public void SetPixels32(Color32[] c) { }
        public void SetPixels(int x, int y, int w, int h, Color[] c) { }
        public Color GetPixel(int x, int y) => Color.white;
        public Color[] GetPixels() => new Color[0];
        public void Apply() { }
        public void Apply(bool updateMipmaps) { }
        public void ReadPixels(Rect source, int destX, int destY) { }
        public byte[] EncodeToPNG() => new byte[0];
        public byte[] EncodeToJPG() => new byte[0];
    }

    public class Sprite : Object
    {
        public static Sprite Create(Texture2D tex, Rect rect, Vector2 pivot) => new Sprite();
        public static Sprite Create(Texture2D tex, Rect rect, Vector2 pivot, float pixelsPerUnit) => new Sprite();
        public static Sprite Create(Texture2D tex, Rect rect, Vector2 pivot, float pixelsPerUnit, uint extrude) => new Sprite();
        public static Sprite Create(Texture2D tex, Rect rect, Vector2 pivot, float pixelsPerUnit, uint extrude, SpriteMeshType meshType) => new Sprite();
        public static Sprite Create(Texture2D tex, Rect rect, Vector2 pivot, float pixelsPerUnit, uint extrude, SpriteMeshType meshType, Vector4 border) => new Sprite();
        public Rect rect => new Rect(0, 0, 0, 0);
    }

    public class Shader : Object
    {
        public static Shader Find(string name) => new Shader();
        public static int PropertyToID(string name) => 0;
    }

    public class Material : Object
    {
        public Material(Shader s) { }
        public Material(Material m) { }
        public Shader shader;
        public Texture mainTexture;
        public Color color = Color.white;
        public int renderQueue;
        public void SetFloat(string n, float v) { }
        public void SetFloat(int id, float v) { }
        public float GetFloat(string n) => 0f;
        public void SetColor(string n, Color c) { }
        public void SetColor(int id, Color c) { }
        public Color GetColor(string n) => Color.white;
        public void SetTexture(string n, Texture t) { }
        public void SetInt(string n, int v) { }
        public void EnableKeyword(string k) { }
        public void DisableKeyword(string k) { }
    }

    public enum IndexFormat { UInt16, UInt32 }

    public class Mesh : Object
    {
        public Vector3[] vertices;
        public int[] triangles;
        public Vector2[] uv;
        public Vector3[] normals;
        public Bounds bounds;
        public IndexFormat indexFormat;
        public int subMeshCount;
        public void SetVertices(Vector3[] v) { vertices = v; }
        public void SetVertices(List<Vector3> v) { vertices = v.ToArray(); }
        public void SetTriangles(int[] t, int sub) { triangles = t; }
        public void SetTriangles(List<int> t, int sub) { triangles = t.ToArray(); }
        public void SetUVs(int ch, Vector2[] u) { uv = u; }
        public void SetUVs(int ch, List<Vector2> u) { uv = u.ToArray(); }
        public void SetNormals(Vector3[] n) { normals = n; }
        public void RecalculateNormals() { }
        public void RecalculateBounds() { }
        public void Clear() { }
        public int vertexCount => vertices == null ? 0 : vertices.Length;
    }

    public class MeshFilter : Component
    {
        public Mesh sharedMesh;
        public Mesh mesh { get { return sharedMesh; } set { sharedMesh = value; } }
    }

    public class MeshRenderer : Renderer
    {
        public new Material sharedMaterial;
        public new Material material { get { return sharedMaterial; } set { sharedMaterial = value; } }
        public Material[] sharedMaterials;
    }

    public class Renderer : Component
    {
        public bool enabled = true;
        public ShadowCastingMode shadowCastingMode;
        public bool receiveShadows;
        public Material sharedMaterial;
        public Material material { get { return sharedMaterial; } set { sharedMaterial = value; } }
    }

    public class SkinnedMeshRenderer : Renderer { }

    public class TextMesh : Component
    {
        public string text;
        public Font font;
        public int fontSize;
        public Color color = Color.white;
        public TextAnchor anchor;
        public TextAlignment alignment;
        public float characterSize = 1f;
        public float lineSpacing = 1f;
        public Vector2 offsetZ;
    }

    public enum TextAnchor { UpperLeft, UpperCenter, UpperRight, MiddleLeft, MiddleCenter, MiddleRight, LowerLeft, LowerCenter, LowerRight }
    public enum TextAlignment { Left, Center, Right }

    public enum FontStyle { Normal, Bold, Italic, BoldAndItalic }
    public enum SpriteMeshType { FullRect, Tight }

    public class Font : Object
    {
        public static Font CreateDynamicFontFromOSFont(string fontname, int size) => null;
        public bool dynamic;
        public int fontSize;
    }

    public static class JsonUtility
    {
        public static string ToJson(object o) => "{}";
        public static string ToJson(object o, bool pretty) => "{}";
        public static T FromJson<T>(string json) => default(T);
    }

    public class ScriptableObject : Object
    {
        public static T CreateInstance<T>() where T : ScriptableObject, new() => new T();
        public static ScriptableObject CreateInstance(System.Type t) => null;
    }

    public static class Resources
    {
        public static T Load<T>(string path) where T : Object => null;
        public static Object Load(string path) => null;
        public static Object Load(string path, Type t) => null;
        public static T GetBuiltinResource<T>(string path) where T : Object => null;
    }

    public enum KeyCode
    {
        None, Escape, Space, Return, Tab, Backspace,
        W, A, S, D, Q, E, R, F,
        UpArrow, DownArrow, LeftArrow, RightArrow,
        Alpha0, Alpha1, Alpha2, Alpha3, Alpha4, Alpha5, Alpha6, Alpha7, Alpha8, Alpha9,
        Mouse0, Mouse1, Mouse2, LeftShift, RightShift, LeftControl, RightControl, LeftAlt, RightAlt,
        F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12
    }

    public static class Input
    {
        public static Vector3 mousePosition => Vector3.zero;
        public static bool GetMouseButton(int b) => false;
        public static bool GetMouseButtonDown(int b) => false;
        public static bool GetMouseButtonUp(int b) => false;
        public static bool GetKey(KeyCode k) => false;
        public static bool GetKeyDown(KeyCode k) => false;
        public static bool GetKeyUp(KeyCode k) => false;
        public static float GetAxis(string name) => 0f;
        public static float GetAxisRaw(string name) => 0f;
        public static int touchCount => 0;
        public static bool anyKeyDown => false;
    }

    public enum RenderTextureFormat { ARGB32, Default, Depth }

    public class RenderTexture : Texture
    {
        public RenderTexture(int w, int h, int depth) { width = w; height = h; }
        public RenderTexture(int w, int h, int depth, RenderTextureFormat f) { width = w; height = h; }
        public static RenderTexture active;
        public void Release() { }
        public bool Create() => true;
    }

    public class ParticleSystem : Component
    {
        public MainModule main => new MainModule();
        public EmissionModule emission => new EmissionModule();
        public ShapeModule shape => new ShapeModule();
        public bool playOnAwake = true;
        public void Play() { }
        public void Stop() { }
        public bool isPlaying => false;
        public void Emit(int n) { }
        public void Clear() { }
        public float time;

        public struct MinMaxCurve
        {
            public float constant;
            public float constantMin;
            public float constantMax;
            public MinMaxCurve(float c) { constant = c; constantMin = c; constantMax = c; }
            public MinMaxCurve(float min, float max) { constant = max; constantMin = min; constantMax = max; }
            public static implicit operator MinMaxCurve(float f) => new MinMaxCurve(f);
            public static implicit operator float(MinMaxCurve c) => c.constant;
        }

        public struct MinMaxColor
        {
            public Color color;
            public MinMaxColor(Color c) { color = c; }
            public static implicit operator MinMaxColor(Color c) => new MinMaxColor(c);
        }

        public struct MainModule
        {
            public MinMaxCurve startLifetime;
            public MinMaxCurve startSpeed;
            public MinMaxCurve startSize;
            public bool startSize3D;
            public MinMaxCurve startSizeX;
            public MinMaxCurve startSizeY;
            public MinMaxCurve startSizeZ;
            public MinMaxColor startColor;
            public MinMaxCurve startRotation;
            public float duration;
            public bool loop;
            public int maxParticles;
            public ParticleSystemSimulationSpace simulationSpace;
            public float gravityModifier;
            public ParticleSystemScalingMode scalingMode;
        }
        public struct EmissionModule
        {
            public bool enabled;
            public MinMaxCurve rateOverTime;
            public MinMaxCurve rateOverDistance;
        }
        public struct ShapeModule
        {
            public bool enabled;
            public ParticleSystemShapeType shapeType;
            public Vector3 position;
            public Vector3 scale;
            public float radius;
            public Vector3 boxThickness;
            public float randomDirectionAmount;
        }
    }

    public enum ParticleSystemRenderMode { Billboard, Stretch, HorizontalBillboard, VerticalBillboard, Mesh, None }

    public class ParticleSystemRenderer : Renderer
    {
        public new Material material { get { return sharedMaterial; } set { sharedMaterial = value; } }
        public ParticleSystemRenderMode renderMode;
    }

    public struct MinMaxCurve
    {
        public float constant;
        public MinMaxCurve(float c) { constant = c; }
        public static implicit operator MinMaxCurve(float f) => new MinMaxCurve(f);
        public static implicit operator float(MinMaxCurve c) => c.constant;
    }

    public struct MinMaxColor
    {
        public Color color;
        public MinMaxColor(Color c) { color = c; }
        public static implicit operator MinMaxColor(Color c) => new MinMaxColor(c);
    }

    public enum ParticleSystemSimulationSpace { Local, World, Custom }
    public enum ParticleSystemScalingMode { Hierarchy, Local, Shape }
    public enum ParticleSystemShapeType { Sphere, SphereShell, Hemisphere, HemisphereShell, Cone, Box, Mesh, ConeShell, Circle, CircleEdge, SingleSidedEdge, MeshRenderer, SkinnedMeshRenderer, BoxShell, BoxEdge, Donut }

    public class LineRenderer : Renderer
    {
        public int positionCount;
        public float startWidth;
        public float endWidth;
        public Color startColor;
        public Color endColor;
        public bool useWorldSpace = true;
        public bool loop;
        public void SetPosition(int i, Vector3 p) { }
        public Vector3 GetPosition(int i) => Vector3.zero;
        public void SetPositions(Vector3[] p) { }
    }

    public class AnimationCurve
    {
        public static AnimationCurve Linear(float t0, float v0, float t1, float v1) => new AnimationCurve();
        public float Evaluate(float t) => 0f;
    }

    public class Gradient
    {
        public Color Evaluate(float t) => Color.white;
    }

    [AttributeUsage(AttributeTargets.Field)]
    public class SerializeFieldAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Field)]
    public class HeaderAttribute : Attribute { public HeaderAttribute(string h) { } }
    [AttributeUsage(AttributeTargets.Field)]
    public class RangeAttribute : Attribute { public RangeAttribute(float min, float max) { } }
    [AttributeUsage(AttributeTargets.Field)]
    public class TooltipAttribute : Attribute { public TooltipAttribute(string t) { } }
    [AttributeUsage(AttributeTargets.Class)]
    public class RequireComponentAttribute : Attribute { public RequireComponentAttribute(Type t) { } }
    [AttributeUsage(AttributeTargets.Class)]
    public class AddComponentMenuAttribute : Attribute { public AddComponentMenuAttribute(string m) { } }
    [AttributeUsage(AttributeTargets.Class)]
    public class ExecuteInEditModeAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Class)]
    public class ExecuteAlwaysAttribute : Attribute { }
}
