using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager.UI;
using UnityEngine;

/// <summary>
/// Imports the XR package samples the project relies on (XR rig with hands, device simulator,
/// hand visuals). Run once from the menu or in batch mode with -executeMethod HoopRushSamples.ImportAll.
/// </summary>
public static class HoopRushSamples
{
    static readonly (string package, string version, string sample)[] Needed =
    {
        ("com.unity.xr.interaction.toolkit", "3.6.1", "Starter Assets"),
        ("com.unity.xr.interaction.toolkit", "3.6.1", "Hands Interaction Demo"),
        ("com.unity.xr.interaction.toolkit", "3.6.1", "XR Device Simulator"),
        ("com.unity.xr.hands", "1.9.0", "HandVisualizer"),
    };

    [MenuItem("Hoop Rush/Import XR Samples")]
    public static void ImportAll()
    {
        foreach (var (package, version, name) in Needed)
        {
            var sample = Sample.FindByPackage(package, version).FirstOrDefault(s => s.displayName == name);
            if (string.IsNullOrEmpty(sample.displayName))
            {
                Debug.LogError($"[HoopRush] Sample not found: {package} {version} / {name}. Available: " +
                               string.Join(", ", Sample.FindByPackage(package, version).Select(s => s.displayName)));
                continue;
            }
            if (sample.isImported)
            {
                Debug.Log($"[HoopRush] Already imported: {name}");
                continue;
            }
            bool ok = sample.Import(Sample.ImportOptions.OverridePreviousImports | Sample.ImportOptions.HideImportWindow);
            Debug.Log($"[HoopRush] Imported {name}: {ok}");
        }
        AssetDatabase.Refresh();
    }
}
