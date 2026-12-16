using UnityEngine;

/// <summary>
/// Removes this GameObject in builds. Used for the XR Device Simulator, which is only
/// for testing on the Mac without a headset and must not run on the Quest.
/// </summary>
public class EditorOnly : MonoBehaviour
{
    void Awake()
    {
        if (!Application.isEditor)
            Destroy(gameObject);
    }
}
