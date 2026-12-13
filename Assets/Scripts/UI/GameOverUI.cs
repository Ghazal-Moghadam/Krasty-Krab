using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Minimal Game Over overlay: title, failure reason, Retry, and Main Menu.
/// Matches LevelCompleteUI styling (Lalezar via LocalizationManager, dark panel).
/// </summary>
public class GameOverUI : MonoBehaviour
{
    public static GameOverUI Instance { get; private set; }

    private GameObject root;
    private TextMeshProUGUI titleLabel;
    private TextMeshProUGUI reasonLabel;
    private Button retryButton;
    private Button mainMenuButton;
    private TextMeshProUGUI retryLabel;
    private TextMeshProUGUI mainMenuLabel;
    private bool built;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        EnsureBuilt();
        Hide();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public static GameOverUI EnsureExists()
    {
        if (Instance != null)
            return Instance;

        GameOverUI existing = FindFirstObjectByType<GameOverUI>();
        if (existing != null)
            return existing;

        GameObject go = new GameObject("GameOverUI");
        return go.AddComponent<GameOverUI>();
    }

    public void Show(string reason)
    {
        EnsureBuilt();
        LocalizationManager fonts = LocalizationManager.EnsureExists();
        if (titleLabel != null)
            fonts.ApplyText(titleLabel, "GAME OVER");
        if (reasonLabel != null)
            fonts.ApplyText(reasonLabel, string.IsNullOrEmpty(reason) ? "Level failed." : reason);
        if (retryLabel != null)
            fonts.ApplyText(retryLabel, "RETRY");
        if (mainMenuLabel != null)
            fonts.ApplyText(mainMenuLabel, "MAIN MENU");

        if (root != null)
            root.SetActive(true);

        // Failure UI owns the screen — clear pause overlay/time freeze.
        GamePauseController pause = GamePauseController.Instance;
        if (pause != null && pause.IsPaused)
            pause.Resume();
    }

    public void Hide()
    {
        if (root != null)
            root.SetActive(false);
    }

    public bool IsVisible => root != null && root.activeSelf;

    private void OnRetryClicked()
    {
        Hide();
        GamePauseController.EnsureExists().Resume();
        LevelDirector.EnsureExists().RestartCurrentLevel();
    }

    private void OnMainMenuClicked()
    {
        Hide();
        GamePauseController.EnsureExists().Resume();
        CampaignEntry.ClearPendingStartNewGame();
        HudPersistence.TearDownForMainMenu();
        LevelCompleteUI complete = LevelCompleteUI.Instance;
        if (complete != null)
            complete.Hide();
        SceneFader.EnsureExists().FadeToScene("MainMenu", null);
    }

    private void EnsureBuilt()
    {
        if (built && root != null)
            return;

        // Dedicated overlay canvas so Retry stays clickable even if scene canvases
        // are destroyed during Kitchen/Restaurant transitions.
        GameObject canvasGo = new GameObject(
            "GameOverCanvas",
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));
        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 220;
        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        DontDestroyOnLoad(canvasGo);

        root = new GameObject("GameOverRoot", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        root.transform.SetParent(canvas.transform, false);
        RectTransform rootRt = root.GetComponent<RectTransform>();
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;
        Image dim = root.GetComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.78f);
        dim.raycastTarget = true;

        GameObject panel = new GameObject("Panel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panel.transform.SetParent(root.transform, false);
        RectTransform panelRt = panel.GetComponent<RectTransform>();
        panelRt.anchorMin = new Vector2(0.5f, 0.5f);
        panelRt.anchorMax = new Vector2(0.5f, 0.5f);
        panelRt.sizeDelta = new Vector2(440f, 320f);
        Image inner = panel.GetComponent<Image>();
        inner.color = new Color(0.14f, 0.08f, 0.08f, 0.97f);

        titleLabel = CreateLabel(panel.transform, "Title", "GAME OVER", 32f, new Vector2(0f, 100f), new Vector2(400f, 44f));
        titleLabel.color = new Color(1f, 0.45f, 0.35f, 1f);
        reasonLabel = CreateLabel(panel.transform, "Reason", "", 18f, new Vector2(0f, 40f), new Vector2(380f, 72f));
        reasonLabel.color = new Color(0.95f, 0.9f, 0.85f, 1f);

        retryButton = CreateButton(panel.transform, "RetryButton", new Vector2(0f, -50f), new Color(0.85f, 0.55f, 0.18f, 1f), out retryLabel);
        retryLabel.text = "RETRY";
        retryButton.onClick.AddListener(OnRetryClicked);

        mainMenuButton = CreateButton(panel.transform, "MainMenuButton", new Vector2(0f, -120f), new Color(0.45f, 0.18f, 0.16f, 1f), out mainMenuLabel);
        mainMenuLabel.text = "MAIN MENU";
        mainMenuButton.onClick.AddListener(OnMainMenuClicked);

        built = true;
    }

    private static Button CreateButton(
        Transform parent,
        string name,
        Vector2 pos,
        Color color,
        out TextMeshProUGUI label)
    {
        GameObject btnGo = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(parent, false);
        RectTransform btnRt = btnGo.GetComponent<RectTransform>();
        btnRt.anchorMin = new Vector2(0.5f, 0.5f);
        btnRt.anchorMax = new Vector2(0.5f, 0.5f);
        btnRt.anchoredPosition = pos;
        btnRt.sizeDelta = new Vector2(220f, 56f);
        Image image = btnGo.GetComponent<Image>();
        image.color = color;
        Button button = btnGo.GetComponent<Button>();
        button.targetGraphic = image;
        label = CreateLabel(btnGo.transform, "Label", "", 22f, Vector2.zero, new Vector2(200f, 40f));
        return button;
    }

    private static TextMeshProUGUI CreateLabel(Transform parent, string name, string text, float size, Vector2 pos, Vector2 dim)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = dim;
        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        tmp.raycastTarget = false;
        return tmp;
    }
}
