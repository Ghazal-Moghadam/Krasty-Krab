using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Reusable full-screen fade used for restaurant &lt;-&gt; kitchen transitions.
/// Survives scene loads via DontDestroyOnLoad.
/// </summary>
public class SceneFader : MonoBehaviour
{
    public static SceneFader Instance { get; private set; }

    [SerializeField] private float fadeDuration = 0.45f;
    [SerializeField] private Color fadeColor = Color.black;

    private Canvas canvas;
    private Image overlay;
    private bool isTransitioning;
    private string pendingSpawnId;
    private float transitionStartedRealtime = -1f;

    public bool IsTransitioning => isTransitioning;
    public string PendingSpawnId => pendingSpawnId;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            // Immediate destroy avoids a scene-placed duplicate lingering and
            // interfering with the persistent fader during Restaurant reloads.
            DestroyImmediate(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += HandleSceneLoaded;
        EnsureOverlay();
        SetAlpha(0f);
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            Instance = null;
        }
    }

    private void Update()
    {
        // Watchdog: never leave the Game View covered in black if a transition
        // coroutine was interrupted (duplicate fader, DestroyImmediate storms, etc.).
        if (!isTransitioning)
        {
            if (overlay != null && overlay.gameObject.activeSelf && overlay.color.a > 0.01f)
                SetAlpha(0f);
            return;
        }

        if (transitionStartedRealtime > 0f
            && Time.realtimeSinceStartup - transitionStartedRealtime > fadeDuration * 2f + 2f)
        {
            CancelTransition();
        }
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureOverlay();

        // Only auto-clear when idle. Active transitions finish Fade(1→0) in
        // TransitionRoutine after LoadSceneAsync completes.
        if (!isTransitioning)
            SetAlpha(0f);
    }

    public static SceneFader EnsureExists()
    {
        if (Instance != null)
            return Instance;

        SceneFader existing = FindFirstObjectByType<SceneFader>();
        if (existing != null)
            return existing;

        GameObject go = new GameObject("SceneFader");
        return go.AddComponent<SceneFader>();
    }

    public void ConsumePendingSpawnId()
    {
        pendingSpawnId = null;
    }

    /// <summary>
    /// Clears a stuck transition if a scene was loaded outside the fade routine.
    /// </summary>
    public void CancelTransition()
    {
        StopAllCoroutines();
        isTransitioning = false;
        transitionStartedRealtime = -1f;
        EnsureOverlay();
        SetAlpha(0f);

        if (GameSession.Instance != null)
            GameSession.Instance.SetGameplayClockSuspended(false);
    }

    public void FadeToScene(string sceneName, string spawnPointId)
    {
        if (isTransitioning || string.IsNullOrEmpty(sceneName))
            return;

        StartCoroutine(TransitionRoutine(sceneName, spawnPointId));
    }

    private IEnumerator TransitionRoutine(string sceneName, string spawnPointId)
    {
        isTransitioning = true;
        transitionStartedRealtime = Time.realtimeSinceStartup;
        pendingSpawnId = spawnPointId;
        EnsureOverlay();

        if (GameSession.Instance != null)
            GameSession.Instance.SetGameplayClockSuspended(true);

        // Request the scene immediately so a stalled frame-driven fade-out cannot
        // block LoadSceneAsync from ever starting. Load progresses concurrently
        // with the fade-out on subsequent player-loop frames.
        AsyncOperation load = SceneManager.LoadSceneAsync(sceneName);
        if (load == null)
        {
            Debug.LogError("SceneFader: LoadSceneAsync failed for '" + sceneName + "'.");
            pendingSpawnId = null;
            if (GameSession.Instance != null)
                GameSession.Instance.SetGameplayClockSuspended(false);
            SetAlpha(0f);
            isTransitioning = false;
            transitionStartedRealtime = -1f;
            yield break;
        }

        yield return Fade(0f, 1f);

        while (!load.isDone)
            yield return null;

        yield return null;
        yield return Fade(1f, 0f);

        if (GameSession.Instance != null)
            GameSession.Instance.SetGameplayClockSuspended(false);

        isTransitioning = false;
        transitionStartedRealtime = -1f;
    }

    private IEnumerator Fade(float from, float to)
    {
        SetAlpha(from);
        float t = 0f;

        while (t < 1f)
        {
            // Frame-tied unscaled time so fades complete consistently in Play Mode
            // (including Editor Step). Watchdog uses realtime as a stuck-state safety net.
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f)
                dt = 1f / 60f;
            t += dt / Mathf.Max(0.01f, fadeDuration);
            SetAlpha(Mathf.Lerp(from, to, Mathf.Clamp01(t)));
            yield return null;
        }

        SetAlpha(to);
    }

    private void EnsureOverlay()
    {
        if (overlay != null)
            return;

        canvas = gameObject.GetComponent<Canvas>();
        if (canvas == null)
            canvas = gameObject.AddComponent<Canvas>();

        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5000;

        if (gameObject.GetComponent<CanvasScaler>() == null)
        {
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }

        if (gameObject.GetComponent<GraphicRaycaster>() == null)
            gameObject.AddComponent<GraphicRaycaster>();

        Transform existing = transform.Find("FadeOverlay");
        GameObject overlayGo = existing != null ? existing.gameObject : new GameObject("FadeOverlay");
        overlayGo.transform.SetParent(transform, false);

        RectTransform rect = overlayGo.GetComponent<RectTransform>();
        if (rect == null)
            rect = overlayGo.AddComponent<RectTransform>();

        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        overlay = overlayGo.GetComponent<Image>();
        if (overlay == null)
            overlay = overlayGo.AddComponent<Image>();

        overlay.color = fadeColor;
        overlay.raycastTarget = true;
    }

    private void SetAlpha(float alpha)
    {
        if (overlay == null)
            return;

        Color color = fadeColor;
        color.a = alpha;
        overlay.color = color;
        overlay.raycastTarget = alpha > 0.01f;
        if (overlay.gameObject.activeSelf != (alpha > 0.001f))
            overlay.gameObject.SetActive(alpha > 0.001f);
    }
}
