using System.Collections;
using System.Reflection;
using UnityEngine;

/// <summary>
/// Some hand-highlight effects from the XR Interaction Toolkit sample rig end up with no theme
/// and throw a NullReferenceException every frame once a hand hovers something. They are purely
/// cosmetic, so this periodically finds any that failed to initialise and switches them off.
/// Reflection is used because the affordance receiver base class is generic.
/// </summary>
public class AffordanceErrorGuard : MonoBehaviour
{
    [SerializeField] float scanInterval = 1f;

    IEnumerator Start()
    {
        var wait = new WaitForSeconds(scanInterval);
        while (true)
        {
            // Receivers set up their theme in OnEnable/Start, so give new ones a moment first.
            yield return wait;
            DisableUnthemedReceivers();
        }
    }

    static void DisableUnthemedReceivers()
    {
        foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (!behaviour.enabled || !IsAffordanceReceiver(behaviour.GetType()))
                continue;
            var themeProperty = behaviour.GetType().GetProperty("affordanceTheme", BindingFlags.Public | BindingFlags.Instance);
            if (themeProperty == null || themeProperty.GetValue(behaviour) != null)
                continue;
            behaviour.enabled = false;
            Debug.Log($"[HoopRush] Disabled {behaviour.GetType().Name} on '{behaviour.name}' (no affordance theme)", behaviour);
        }
    }

    static bool IsAffordanceReceiver(System.Type type)
    {
        for (var t = type; t != null; t = t.BaseType)
            if (t.Name.StartsWith("BaseAsyncAffordanceStateReceiver"))
                return true;
        return false;
    }
}
