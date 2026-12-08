// UnityEditor 桩：仅供本地编译检查（编辑器脚本 CampusBuilder 用）。
using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UnityEditor
{
    [AttributeUsage(AttributeTargets.Method)]
    public class MenuItemAttribute : Attribute
    {
        public MenuItemAttribute(string path) { }
        public MenuItemAttribute(string path, bool isValidateFunction) { }
        public MenuItemAttribute(string path, bool isValidateFunction, int priority) { }
    }

    public static class AssetDatabase
    {
        public static void ImportAsset(string path) { }
        public static void ImportAsset(string path, ImportAssetOptions o) { }
        public static T LoadAssetAtPath<T>(string path) where T : UnityEngine.Object => null;
        public static void SaveAssets() { }
        public static void Refresh() { }
        public static void CreateAsset(UnityEngine.Object asset, string path) { }
        public static bool DeleteAsset(string path) => true;
    }

    public enum ImportAssetOptions { Default, ForceUpdate }

    public static class EditorBuildSettings
    {
        public static EditorBuildSettingsScene[] scenes;
    }

    public class EditorBuildSettingsScene
    {
        public string path;
        public bool enabled;
        public EditorBuildSettingsScene(string path, bool enabled) { this.path = path; this.enabled = enabled; }
    }

    public enum BuildTarget
    {
        StandaloneWindows64, StandaloneOSX, StandaloneLinux64,
        WebGL, Android, iOS, StandaloneWindows, NoTarget
    }

    public enum BuildTargetGroup { Standalone, Android, iOS, WebGL, Unknown }

    [Flags]
    public enum BuildOptions
    {
        None = 0, Development = 1, AutoRunPlayer = 2, ShowBuiltPlayer = 4,
        BuildAdditionalStreamedScenes = 8, AcceptExternalModificationsToPlayer = 16,
        StrictMode = 32, IncludeTestAssemblies = 64
    }

    public enum ScriptingImplementation { Mono2x, IL2CPP, WinRTDotNet }

    public enum BuildResult { Succeeded, Failed, Cancelled, Unknown }

    public class BuildSummary
    {
        public BuildResult result;
        public ulong totalSize;
        public BuildTarget platform;
    }

    public class BuildReport
    {
        public BuildSummary summary = new BuildSummary();
    }

    public class BuildPlayerOptions
    {
        public string[] scenes;
        public string locationPathName;
        public BuildTarget target;
        public BuildOptions options;
        public BuildTargetGroup targetGroup;
    }

    public static class BuildPipeline
    {
        public static BuildReport BuildPlayer(BuildPlayerOptions options) => new BuildReport();
    }

    public static class PlayerSettings
    {
        public static string productName;
        public static string companyName;
        public static string bundleVersion;
        public static void SetScriptingBackend(BuildTargetGroup group, ScriptingImplementation backend) { }
        public static void SetArchitecture(BuildTargetGroup group, int architecture) { }
    }

    public static class EditorUserBuildSettings
    {
        public static bool SwitchActiveBuildTarget(BuildTargetGroup group, BuildTarget target) => true;
        public static BuildTarget activeBuildTarget => BuildTarget.StandaloneWindows64;
    }

    public static class EditorUtility
    {
        public static bool DisplayDialog(string title, string message, string ok) => true;
        public static void SetDirty(UnityEngine.Object obj) { }
    }

    public class Editor : UnityEngine.Object { }

    public class SerializedObject
    {
        public SerializedObject(UnityEngine.Object obj) { }
        public SerializedProperty FindProperty(string name) => new SerializedProperty();
        public void ApplyModifiedProperties() { }
        public void Update() { }
    }

    public class SerializedProperty
    {
        public void ClearArray() { }
        public void InsertArrayElementAtIndex(int i) { }
        public SerializedProperty GetArrayElementAtIndex(int i) => new SerializedProperty();
        public UnityEngine.Object objectReferenceValue { get; set; }
        public int arraySize { get; set; }
        public string stringValue { get; set; }
        public float floatValue { get; set; }
        public int intValue { get; set; }
        public bool boolValue { get; set; }
    }
}

namespace UnityEditor.SceneManagement
{
    public enum NewSceneSetup { EmptyScene, DefaultGameObjects }
    public enum NewSceneMode { Single, Additive }

    public static class EditorSceneManager
    {
        public static Scene NewScene(NewSceneSetup setup, NewSceneMode mode) => new Scene();
        public static Scene OpenScene(string path) => new Scene();
        public static bool SaveScene(Scene scene, string path) => true;
        public static Scene GetActiveScene() => new Scene();
        public static void MarkSceneDirty(Scene scene) { }
    }
}

namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        public string name;
        public string path;
        public bool IsValid() => false;
    }

    public enum LoadSceneMode { Single, Additive }

    public static class SceneManager
    {
        public static Scene GetActiveScene() => new Scene();
        public static void LoadScene(string name) { }
        public static void LoadScene(string name, LoadSceneMode mode) { }
        public static int sceneCount => 1;
    }
}
