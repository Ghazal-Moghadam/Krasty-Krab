using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Keeps the gameplay HUD alive across restaurant/kitchen scene loads.
/// Exactly one instance should exist for the whole play session.
/// Destroyed when returning to MainMenu so gameplay UI cannot overlay the menu.
/// </summary>
public class HudPersistence : MonoBehaviour
{
    public static HudPersistence Instance { get; private set; }

    private bool sceneHooked;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        HookScene();
    }

    private void OnDestroy()
    {
        UnhookScene();
        if (Instance == this)
            Instance = null;
    }

    private void HookScene()
    {
        if (sceneHooked)
            return;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        sceneHooked = true;
    }

    private void UnhookScene()
    {
        if (!sceneHooked)
            return;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        sceneHooked = false;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "MainMenu")
            TearDownForMainMenu();
    }

    /// <summary>
    /// Removes persistent gameplay HUD when returning to MainMenu.
    /// Uses DestroyImmediate so overlays cannot linger across the fade frame.
    /// </summary>
    public static void TearDownForMainMenu()
    {
        if (LevelCompleteUI.Instance != null)
            LevelCompleteUI.Instance.Hide();

        if (GameOverUI.Instance != null)
            GameOverUI.Instance.Hide();

        MobileTouchControls.TearDown();

        // Collect roots first — destroying while iterating FindObjects is unsafe.
        System.Collections.Generic.HashSet<GameObject> roots = new System.Collections.Generic.HashSet<GameObject>();

        if (Instance != null)
        {
            roots.Add(Instance.gameObject);
            Instance = null;
        }

        if (KitchenCustomerPatienceHud.Instance != null)
        {
            roots.Add(KitchenCustomerPatienceHud.Instance.gameObject);
            // Instance cleared in OnDestroy
        }

        GameplayHud[] huds = Object.FindObjectsByType<GameplayHud>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < huds.Length; i++)
        {
            if (huds[i] == null)
                continue;
            roots.Add(huds[i].transform.root.gameObject);
        }

        OrderUI[] orders = Object.FindObjectsByType<OrderUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < orders.Length; i++)
        {
            if (orders[i] == null)
                continue;
            if (IsDontDestroyOnLoad(orders[i].gameObject))
                roots.Add(orders[i].transform.root.gameObject);
        }

        foreach (GameObject root in roots)
        {
            if (root != null)
                Object.DestroyImmediate(root);
        }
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

        if (scene.name == "DontDestroyOnLoad")
            return true;

        return string.IsNullOrEmpty(scene.path);
    }
}
