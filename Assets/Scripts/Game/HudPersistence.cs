using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Keeps the gameplay HUD alive across restaurant/kitchen scene loads.
/// Exactly one instance should exist for the whole play session.
/// </summary>
public class HudPersistence : MonoBehaviour
{
    public static HudPersistence Instance { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    /// <summary>
    /// True for objects moved to the DontDestroyOnLoad scene.
    /// </summary>
    public static bool IsDontDestroyOnLoad(GameObject go)
    {
        if (go == null)
            return false;

        Scene scene = go.scene;
        if (!scene.IsValid())
            return true;

        // Unity names the hideen DDOL scene "DontDestroyOnLoad"; path is often empty.
        if (scene.name == "DontDestroyOnLoad")
            return true;

        return string.IsNullOrEmpty(scene.path);
    }
}
