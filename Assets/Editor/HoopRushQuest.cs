using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Hands.OpenXR;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;

/// <summary>
/// Quest build helpers: one menu item applies the Android/OpenXR/hand-tracking settings,
/// the other builds the APK. Needs Android Build Support installed through Unity Hub.
/// </summary>
public static class HoopRushQuest
{
    const string ApkPath = "Builds/HoopRush.apk";
    const string XrSettingsPath = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";

    [MenuItem("Hoop Rush/Quest/1. Apply Quest Settings")]
    public static void ApplySettings()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("[HoopRush] Stop Play mode before applying the Quest settings.");
            return;
        }
        if (!HasAndroidSupport())
            return;

        // Player settings required by Quest: 64-bit IL2CPP, Vulkan, linear colour.
        PlayerSettings.productName = "Hoop Rush";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.hooprush.vr");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)29;
        PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.GameActivity;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.colorSpace = ColorSpace.Linear;

        // Start OpenXR automatically on Android only, so the Editor keeps using the simulator.
        XRManagerSettings manager = GetAndroidXrManager();
        bool loaderOk = XRPackageMetadataStore.AssignLoader(manager, typeof(OpenXRLoader).FullName, BuildTargetGroup.Android);

        FeatureHelpers.RefreshFeatures(BuildTargetGroup.Android);
        OpenXRSettings openXr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        openXr.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
        openXr.latencyOptimization = OpenXRSettings.LatencyOptimization.PrioritizeInputPolling;

        bool featuresOk = Enable<MetaQuestFeature>(openXr)
                          & Enable<HandTracking>(openXr)
                          & Enable<MetaHandTrackingAim>(openXr)
                          & Enable<OculusTouchControllerProfile>(openXr);

        EditorUtility.SetDirty(openXr);
        AssetDatabase.SaveAssets();

        if (loaderOk && featuresOk)
            Debug.Log("[HoopRush] Quest settings applied.");
        else
            Debug.LogError($"[HoopRush] Quest settings incomplete (OpenXR loader: {loaderOk}, features: {featuresOk}).");
    }

    [MenuItem("Hoop Rush/Quest/2. Build APK")]
    public static void BuildApk()
    {
        if (!HasAndroidSupport())
            return;

        Directory.CreateDirectory(Path.GetDirectoryName(ApkPath));
        EditorUserBuildSettings.buildAppBundle = false;
        var report = BuildPipeline.BuildPlayer(new[] { "Assets/Scenes/Court.unity" }, ApkPath, BuildTarget.Android, BuildOptions.None);
        Debug.Log($"[HoopRush] Build {report.summary.result}: {Path.GetFullPath(ApkPath)}");
        if (!Application.isBatchMode && File.Exists(ApkPath))
            EditorUtility.RevealInFinder(ApkPath);
    }

    /// <summary>Unity only creates the Android OpenXR settings when the Android module is installed.</summary>
    static bool HasAndroidSupport()
    {
        if (BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            return true;

        const string message = "Android Build Support is not installed. Add it in Unity Hub (Installs > Manage > Add modules), then restart Unity.";
        Debug.LogError("[HoopRush] " + message);
        if (!Application.isBatchMode)
            EditorUtility.DisplayDialog("Hoop Rush", message, "OK");
        return false;
    }

    static XRManagerSettings GetAndroidXrManager()
    {
        if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget all) || all == null)
        {
            all = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(all, XrSettingsPath);
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, all, true);
        }
        if (!all.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
            all.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
        return all.ManagerSettingsForBuildTarget(BuildTargetGroup.Android);
    }

    static bool Enable<T>(OpenXRSettings settings) where T : OpenXRFeature
    {
        var feature = settings.GetFeature<T>();
        if (feature == null)
        {
            Debug.LogError($"[HoopRush] OpenXR feature not found: {typeof(T).Name}");
            return false;
        }
        feature.enabled = true;
        EditorUtility.SetDirty(feature);
        return true;
    }
}
