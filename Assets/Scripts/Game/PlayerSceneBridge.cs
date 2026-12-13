using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Keeps the player across restaurant/kitchen loads and places them at the requested spawn point.
/// </summary>
public class PlayerSceneBridge : MonoBehaviour
{
    public static PlayerSceneBridge Instance { get; private set; }

    private GameObject playerRoot;
    private bool registered;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            SceneManager.sceneLoaded -= HandleSceneLoaded;
    }

    public static void PrepareForSceneChange(GameObject player)
    {
        PlayerSceneBridge bridge = Instance;
        if (bridge == null)
        {
            GameObject go = new GameObject("PlayerSceneBridge");
            bridge = go.AddComponent<PlayerSceneBridge>();
        }

        bridge.RegisterPlayer(player);
    }

    private void RegisterPlayer(GameObject player)
    {
        if (player == null)
            return;

        playerRoot = player;
        if (!registered)
        {
            DontDestroyOnLoad(playerRoot);
            registered = true;
        }
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // Only clean duplicates after an intentional scene change with a tracked player.
        if (playerRoot == null)
            return;

        CleanupDuplicatePlayers();
        CleanupDuplicateHud();

        string spawnId = SceneFader.Instance != null ? SceneFader.Instance.PendingSpawnId : null;
        PlayerSpawnPoint[] points = FindObjectsByType<PlayerSpawnPoint>(FindObjectsSortMode.None);
        Transform chosen = null;
        for (int i = 0; i < points.Length; i++)
        {
            if (points[i] != null && points[i].SpawnId == spawnId)
            {
                chosen = points[i].transform;
                break;
            }
        }

        if (chosen == null && points.Length > 0)
            chosen = points[0].transform;

        if (chosen != null)
        {
            Rigidbody2D rb = playerRoot.GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
                rb.angularVelocity = 0f;
                rb.position = chosen.position;
            }

            playerRoot.transform.position = chosen.position;
        }
        else if (playerRoot != null)
        {
            Rigidbody2D rb = playerRoot.GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
                rb.angularVelocity = 0f;
            }
        }

        // Drop any held virtual-stick direction from the previous scene.
        if (MobileTouchControls.Instance != null)
            MobileTouchControls.Instance.ResetInputState();
        else
            MobileTouchInput.ClearMoveAxis();

        // Make sure the persistent player is active and renderable after a load.
        if (!playerRoot.activeSelf)
            playerRoot.SetActive(true);

        Transform visual = playerRoot.transform.Find("Visual");
        if (visual != null && !visual.gameObject.activeSelf)
            visual.gameObject.SetActive(true);

        SpriteRenderer spriteRenderer = playerRoot.GetComponentInChildren<SpriteRenderer>(true);
        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = true;
            Color color = spriteRenderer.color;
            color.a = 1f;
            spriteRenderer.color = color;
        }

        CameraFollow2D cam = FindFirstObjectByType<CameraFollow2D>();
        if (cam != null)
        {
            cam.SetTarget(playerRoot.transform);
            cam.SnapToTarget();
        }

        if (SceneFader.Instance != null)
            SceneFader.Instance.ConsumePendingSpawnId();
    }

    private void CleanupDuplicatePlayers()
    {
        PlayerMovement[] players = FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i] == null)
                continue;

            if (playerRoot != null && players[i].gameObject == playerRoot)
                continue;

            // Remove the scene copy immediately so it cannot receive input this frame.
            DestroyImmediate(players[i].gameObject);
        }
    }

    private static void CleanupDuplicateHud()
    {
        OrderUI[] uis = FindObjectsByType<OrderUI>(FindObjectsSortMode.None);
        if (uis.Length == 0)
            return;

        // ALWAYS keep the DontDestroyOnLoad / HudPersistence singleton HUD.
        // Previously the first found UI was kept, which often was the NEW scene copy,
        // destroying the persistent HUD when returning Restaurant ← Kitchen.
        OrderUI keep = null;
        for (int i = 0; i < uis.Length; i++)
        {
            if (uis[i] == null)
                continue;

            GameObject root = uis[i].transform.root.gameObject;
            if (HudPersistence.IsDontDestroyOnLoad(root)
                || root.GetComponent<HudPersistence>() != null
                || uis[i].GetComponentInParent<HudPersistence>() != null)
            {
                keep = uis[i];
                break;
            }
        }

        if (keep == null && HudPersistence.Instance != null)
            keep = HudPersistence.Instance.GetComponentInChildren<OrderUI>(true);

        if (keep == null)
            keep = uis[0];

        for (int i = 0; i < uis.Length; i++)
        {
            if (uis[i] == null || uis[i] == keep)
                continue;

            GameObject root = uis[i].transform.root.gameObject;
            // Never destroy the persistent HUD root by mistake.
            if (HudPersistence.Instance != null && root == HudPersistence.Instance.gameObject)
                continue;

            DestroyImmediate(root);
        }

        if (keep != null)
        {
            if (!keep.gameObject.activeInHierarchy)
                keep.gameObject.SetActive(true);
            keep.HandleSceneReloaded();
        }
    }
}
