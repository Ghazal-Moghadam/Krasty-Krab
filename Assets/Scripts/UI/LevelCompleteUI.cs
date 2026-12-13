using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Level results overlay: stars, economy summary, customers, unlocks, Continue / Main Menu.
/// </summary>
public class LevelCompleteUI : MonoBehaviour
{
    public static LevelCompleteUI Instance { get; private set; }

    [Header("Panel")]
    [SerializeField] private Sprite panelBackgroundSprite;
    [SerializeField] private Sprite continueButtonSprite;

    [Header("Star Sprites")]
    [Tooltip("0 stars sprite (Hud_36).")]
    [SerializeField] private Sprite zeroStarSprite;
    [Tooltip("1 star sprite (Hud_30).")]
    [SerializeField] private Sprite oneStarSprite;
    [Tooltip("2 stars sprite (Hud_31).")]
    [SerializeField] private Sprite twoStarsSprite;
    [Tooltip("3 stars sprite (Hud_32).")]
    [SerializeField] private Sprite threeStarsSprite;

    private GameObject root;
    private Image panelImage;
    private Image starsImage;
    private TextMeshProUGUI titleLabel;
    private TextMeshProUGUI detailLabel;
    private TextMeshProUGUI resultsLabel;
    private TextMeshProUGUI unlockLabel;
    private Image continueImage;
    private Button continueButton;
    private TextMeshProUGUI continueLabel;
    private Button mainMenuButton;
    private TextMeshProUGUI mainMenuLabel;
    private bool built;
    private bool campaignComplete;
    private LevelDefinition lastDefinition;
    private int lastStars;
    private int lastSatisfactionDelta;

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

    public static LevelCompleteUI EnsureExists()
    {
        if (Instance != null)
            return Instance;

        LevelCompleteUI existing = FindFirstObjectByType<LevelCompleteUI>();
        if (existing != null)
            return existing;

        GameObject prefab = Resources.Load<GameObject>("UI/LevelCompleteUI");
        if (prefab != null)
        {
            GameObject instance = Instantiate(prefab);
            instance.name = "LevelCompleteUI";
            return instance.GetComponent<LevelCompleteUI>();
        }

        GameObject go = new GameObject("LevelCompleteUI");
        return go.AddComponent<LevelCompleteUI>();
    }

    public void Show(LevelDefinition definition, int stars, int satisfactionDelta)
    {
        Show(definition, stars, satisfactionDelta, campaignComplete: false);
    }

    public void Show(LevelDefinition definition, int stars, int satisfactionDelta, bool campaignComplete)
    {
        GameSession session = GameSession.EnsureExists();
        LevelDirector director = LevelDirector.Instance;
        int served = director != null ? director.CustomersPaidThisLevel : 0;
        int abandoned = director != null ? director.CustomersAbandonedThisLevel : 0;
        ShowResults(
            definition,
            stars,
            satisfactionDelta,
            session.LevelRevenueEarned,
            session.LevelMoneySpent,
            session.Money,
            served,
            abandoned,
            session.SatisfactionScore,
            campaignComplete);
    }

    public void ShowResults(
        LevelDefinition definition,
        int stars,
        int satisfactionDelta,
        float revenue,
        float spent,
        float balance,
        int served,
        int abandoned,
        int satisfactionScore,
        bool campaignComplete)
    {
        EnsureBuilt();
        EnsureResultsLabel();
        EnsureUnlockLabel();
        EnsureMainMenuButton();
        this.campaignComplete = campaignComplete;
        lastDefinition = definition;
        lastStars = stars;
        lastSatisfactionDelta = satisfactionDelta;
        root.SetActive(true);

        LocalizationManager fonts = LocalizationManager.EnsureExists();

        if (titleLabel != null)
        {
            if (campaignComplete)
                fonts.ApplyText(titleLabel, "Campaign Complete!");
            else if (definition != null)
                fonts.ApplyText(titleLabel, "Level " + definition.levelNumber + " Results");
            else
                fonts.ApplyText(titleLabel, "Level Results");
        }

        if (detailLabel != null)
        {
            fonts.ApplyText(detailLabel, "Stars: " + stars + "   Satisfaction +" + satisfactionDelta);
        }

        if (resultsLabel != null)
        {
            string body =
                "Revenue: $" + revenue.ToString("0.##") + "\n"
                + "Spent: $" + spent.ToString("0.##") + "\n"
                + "Balance: $" + balance.ToString("0.##") + "\n"
                + "Served: " + served + "   Left unhappy: " + abandoned + "\n"
                + "Satisfaction: " + satisfactionScore;
            fonts.ApplyText(resultsLabel, body);
            resultsLabel.gameObject.SetActive(true);
        }

        string unlockText = BuildUnlockAnnouncement(definition, campaignComplete);
        if (unlockLabel != null)
        {
            fonts.ApplyText(unlockLabel, unlockText);
            unlockLabel.gameObject.SetActive(!string.IsNullOrEmpty(unlockText));
        }

        if (starsImage != null)
        {
            starsImage.sprite = ResolveStarSprite(stars);
            starsImage.enabled = starsImage.sprite != null;
            starsImage.preserveAspect = true;
        }

        if (panelImage != null && panelBackgroundSprite != null)
            panelImage.sprite = panelBackgroundSprite;

        if (continueImage != null && continueButtonSprite != null)
            continueImage.sprite = continueButtonSprite;

        if (continueLabel != null)
            fonts.ApplyText(continueLabel, campaignComplete ? "Finish" : "Continue");
        if (mainMenuLabel != null)
            fonts.ApplyText(mainMenuLabel, "Main Menu");
    }

    /// <summary>
    /// Main Menu history viewer — shows saved results or an empty state. No fabricated data.
    /// </summary>
    public void ShowHistoryFromSave()
    {
        EnsureBuilt();
        EnsureResultsLabel();
        EnsureUnlockLabel();
        EnsureMainMenuButton();
        campaignComplete = false;
        root.SetActive(true);

        LocalizationManager fonts = LocalizationManager.EnsureExists();
        if (titleLabel != null)
            fonts.ApplyText(titleLabel, "Results");
        if (detailLabel != null)
            fonts.ApplyText(detailLabel, "Saved level history");

        var results = GameSaveSystem.GetLevelResults();
        if (results == null || results.Count == 0)
        {
            if (resultsLabel != null)
            {
                fonts.ApplyText(resultsLabel, "No saved results yet.\nComplete a level to see history here.");
                resultsLabel.gameObject.SetActive(true);
            }
        }
        else
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < results.Count; i++)
            {
                GameSaveSystem.LevelResultRecord r = results[i];
                if (r == null)
                    continue;
                sb.Append("L").Append(r.LevelNumber)
                    .Append("  ★").Append(r.Stars)
                    .Append("  $").Append(r.FinalBalance.ToString("0.##"))
                    .Append("  served ").Append(r.CustomersServed)
                    .Append("  left ").Append(r.CustomersAbandoned);
                if (i < results.Count - 1)
                    sb.Append('\n');
            }
            if (resultsLabel != null)
            {
                fonts.ApplyText(resultsLabel, sb.ToString());
                resultsLabel.gameObject.SetActive(true);
            }
        }

        if (unlockLabel != null)
            unlockLabel.gameObject.SetActive(false);
        if (starsImage != null)
            starsImage.enabled = false;
        if (continueLabel != null)
            fonts.ApplyText(continueLabel, "Close");
        if (mainMenuLabel != null)
            fonts.ApplyText(mainMenuLabel, "Main Menu");
        campaignComplete = true; // Close acts as Finish (no ContinueToNextLevel)
    }

    private static string BuildUnlockAnnouncement(LevelDefinition completed, bool isCampaignComplete)
    {
        if (isCampaignComplete || completed == null)
            return string.Empty;

        LevelCatalog catalog = null;
        if (GameSession.Instance != null)
            catalog = GameSession.Instance.LevelCatalog;
        if (catalog == null)
            catalog = Resources.Load<LevelCatalog>("LevelCatalog");
        if (catalog == null)
            return string.Empty;

        LevelDefinition next = catalog.GetExactLevel(completed.levelNumber + 1);
        if (next == null || !catalog.IsCampaignLevel(next))
            return string.Empty;

        if (completed.levelNumber == 1)
        {
            return "Unlocked for Level " + next.levelNumber
                + ":\n• Ingredient Quality Upgrades\n• Carry & Prep Speed upgrades";
        }

        if (completed.levelNumber == 2)
        {
            return "Unlocked for Level " + next.levelNumber
                + ":\n• Fries orders return\n• Carry capacity: " + next.carryCapacity;
        }

        if (completed.levelNumber == 3)
        {
            return "Level " + next.levelNumber
                + " — Final campaign challenge!\nAll previous unlocks remain available.";
        }

        return string.Empty;
    }

    public void Hide()
    {
        if (root != null)
            root.SetActive(false);
    }

    public bool IsVisible => root != null && root.activeSelf;

    private void EnsureUnlockLabel()
    {
        if (unlockLabel != null || root == null)
            return;

        Transform panel = root.transform.Find("Panel");
        if (panel == null)
            return;

        Transform existing = panel.Find("Unlocks");
        if (existing != null)
        {
            unlockLabel = existing.GetComponent<TextMeshProUGUI>();
            return;
        }

        unlockLabel = CreateLabel(panel, "Unlocks", "", 15.4f, new Vector2(0f, -95f), new Vector2(420f, 56f));
        unlockLabel.color = new Color(0.95f, 0.88f, 0.55f, 1f);
        unlockLabel.gameObject.SetActive(false);
    }

    private void EnsureResultsLabel()
    {
        if (resultsLabel != null || root == null)
            return;
        Transform panel = root.transform.Find("Panel");
        if (panel == null)
            return;
        Transform existing = panel.Find("ResultsBody");
        if (existing != null)
        {
            resultsLabel = existing.GetComponent<TextMeshProUGUI>();
            return;
        }
        resultsLabel = CreateLabel(panel, "ResultsBody", "", 17.6f, new Vector2(0f, 20f), new Vector2(420f, 120f));
        resultsLabel.alignment = TextAlignmentOptions.Center;
    }

    private void EnsureMainMenuButton()
    {
        if (mainMenuButton != null || root == null)
            return;
        Transform panel = root.transform.Find("Panel");
        if (panel == null)
            return;
        Transform existing = panel.Find("MainMenuButton");
        if (existing != null)
        {
            mainMenuButton = existing.GetComponent<Button>();
            mainMenuLabel = existing.GetComponentInChildren<TextMeshProUGUI>();
            return;
        }

        GameObject btnGo = new GameObject("MainMenuButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(panel, false);
        RectTransform btnRt = btnGo.GetComponent<RectTransform>();
        btnRt.anchorMin = new Vector2(0.5f, 0.5f);
        btnRt.anchorMax = new Vector2(0.5f, 0.5f);
        btnRt.anchoredPosition = new Vector2(110f, -175f);
        btnRt.sizeDelta = new Vector2(180f, 52f);
        Image img = btnGo.GetComponent<Image>();
        img.color = new Color(0.35f, 0.4f, 0.48f, 1f);
        mainMenuButton = btnGo.GetComponent<Button>();
        mainMenuButton.targetGraphic = img;
        mainMenuButton.onClick.AddListener(OnMainMenuClicked);
        mainMenuLabel = CreateLabel(btnGo.transform, "Label", "Main Menu", 19.8f, Vector2.zero, new Vector2(160f, 36f));
    }

    private Sprite ResolveStarSprite(int stars)
    {
        if (stars >= 3)
            return threeStarsSprite != null ? threeStarsSprite : twoStarsSprite;
        if (stars == 2)
            return twoStarsSprite != null ? twoStarsSprite : oneStarSprite;
        if (stars == 1)
            return oneStarSprite != null ? oneStarSprite : zeroStarSprite;
        return zeroStarSprite != null ? zeroStarSprite : oneStarSprite;
    }

    private void OnContinueClicked()
    {
        Hide();
        if (campaignComplete)
        {
            // Finish / Close from campaign complete or history view.
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != "MainMenu")
                SceneFader.EnsureExists().FadeToScene("MainMenu", null);
            return;
        }

        LevelDirector.EnsureExists().ContinueToNextLevel();
    }

    private void OnMainMenuClicked()
    {
        Hide();
        GameSaveSystem.SaveNow();
        SceneFader.EnsureExists().FadeToScene("MainMenu", null);
    }

    private void EnsureBuilt()
    {
        if (built && root != null)
            return;

        Canvas canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null)
        {
            GameObject canvasGo = new GameObject("LevelCompleteCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 200;
            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            DontDestroyOnLoad(canvasGo);
        }

        root = new GameObject("LevelCompleteRoot", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        root.transform.SetParent(canvas.transform, false);
        RectTransform rootRt = root.GetComponent<RectTransform>();
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;
        panelImage = root.GetComponent<Image>();
        panelImage.color = new Color(0f, 0f, 0f, 0.72f);
        panelImage.raycastTarget = true;

        GameObject panel = new GameObject("Panel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panel.transform.SetParent(root.transform, false);
        RectTransform panelRt = panel.GetComponent<RectTransform>();
        panelRt.anchorMin = new Vector2(0.5f, 0.5f);
        panelRt.anchorMax = new Vector2(0.5f, 0.5f);
        panelRt.sizeDelta = new Vector2(520f, 520f);
        Image inner = panel.GetComponent<Image>();
        inner.color = new Color(0.12f, 0.1f, 0.08f, 0.96f);
        if (panelBackgroundSprite != null)
            inner.sprite = panelBackgroundSprite;

        // Text sizes are prior defaults × 1.1 (title 28→30.8, body 16→17.6, etc.).
        titleLabel = CreateLabel(panel.transform, "Title", "Level Results", 30.8f, new Vector2(0f, 210f), new Vector2(480f, 40f));
        detailLabel = CreateLabel(panel.transform, "Detail", "", 19.8f, new Vector2(0f, 170f), new Vector2(460f, 28f));

        GameObject starsGo = new GameObject("Stars", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        starsGo.transform.SetParent(panel.transform, false);
        RectTransform starsRt = starsGo.GetComponent<RectTransform>();
        starsRt.anchorMin = new Vector2(0.5f, 0.5f);
        starsRt.anchorMax = new Vector2(0.5f, 0.5f);
        starsRt.anchoredPosition = new Vector2(0f, 120f);
        starsRt.sizeDelta = new Vector2(200f, 64f);
        starsImage = starsGo.GetComponent<Image>();
        starsImage.preserveAspect = true;
        starsImage.raycastTarget = false;

        resultsLabel = CreateLabel(panel.transform, "ResultsBody", "", 17.6f, new Vector2(0f, 20f), new Vector2(460f, 120f));
        unlockLabel = CreateLabel(panel.transform, "Unlocks", "", 15.4f, new Vector2(0f, -95f), new Vector2(460f, 56f));
        unlockLabel.color = new Color(0.95f, 0.88f, 0.55f, 1f);
        unlockLabel.gameObject.SetActive(false);

        GameObject btnGo = new GameObject("ContinueButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(panel.transform, false);
        RectTransform btnRt = btnGo.GetComponent<RectTransform>();
        btnRt.anchorMin = new Vector2(0.5f, 0.5f);
        btnRt.anchorMax = new Vector2(0.5f, 0.5f);
        btnRt.anchoredPosition = new Vector2(-110f, -175f);
        btnRt.sizeDelta = new Vector2(180f, 52f);
        continueImage = btnGo.GetComponent<Image>();
        continueImage.color = Color.white;
        if (continueButtonSprite != null)
            continueImage.sprite = continueButtonSprite;
        else
            continueImage.color = new Color(0.85f, 0.65f, 0.2f, 1f);
        continueButton = btnGo.GetComponent<Button>();
        continueButton.targetGraphic = continueImage;
        continueButton.onClick.AddListener(OnContinueClicked);
        continueLabel = CreateLabel(btnGo.transform, "ContinueLabel", "Continue", 19.8f, Vector2.zero, new Vector2(160f, 36f));

        GameObject menuGo = new GameObject("MainMenuButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        menuGo.transform.SetParent(panel.transform, false);
        RectTransform menuRt = menuGo.GetComponent<RectTransform>();
        menuRt.anchorMin = new Vector2(0.5f, 0.5f);
        menuRt.anchorMax = new Vector2(0.5f, 0.5f);
        menuRt.anchoredPosition = new Vector2(110f, -175f);
        menuRt.sizeDelta = new Vector2(180f, 52f);
        Image menuImg = menuGo.GetComponent<Image>();
        menuImg.color = new Color(0.35f, 0.4f, 0.48f, 1f);
        mainMenuButton = menuGo.GetComponent<Button>();
        mainMenuButton.targetGraphic = menuImg;
        mainMenuButton.onClick.AddListener(OnMainMenuClicked);
        mainMenuLabel = CreateLabel(menuGo.transform, "Label", "Main Menu", 19.8f, Vector2.zero, new Vector2(160f, 36f));

        built = true;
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
