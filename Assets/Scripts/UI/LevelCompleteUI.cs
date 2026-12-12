using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Level complete overlay with configurable star sprites and Continue button.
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
    private TextMeshProUGUI unlockLabel;
    private Image continueImage;
    private Button continueButton;
    private TextMeshProUGUI continueLabel;
    private bool built;
    private bool campaignComplete;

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
        EnsureBuilt();
        EnsureUnlockLabel();
        this.campaignComplete = campaignComplete;
        root.SetActive(true);

        if (titleLabel != null)
        {
            if (campaignComplete)
                titleLabel.text = "Campaign Complete!";
            else if (definition != null)
                titleLabel.text = "Level " + definition.levelNumber + " Complete!";
            else
                titleLabel.text = "Level Complete!";
        }

        if (detailLabel != null)
        {
            if (campaignComplete)
                detailLabel.text = "Satisfaction +" + satisfactionDelta + "  -  You cleared every level!";
            else
                detailLabel.text = "Satisfaction +" + satisfactionDelta;
        }

        string unlockText = BuildUnlockAnnouncement(definition, campaignComplete);
        if (unlockLabel != null)
        {
            unlockLabel.text = unlockText;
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
            continueLabel.text = campaignComplete ? "Finish" : "Continue";
    }

    /// <summary>
    /// Session-only unlock copy shown when completing a level that unlocks features on Continue.
    /// Uses the next level's authored definition for capacity text (not hardcoded capacities).
    /// </summary>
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
            return "Unlocked for Level " + next.levelNumber + ":\n"
                + "• Octopus Assistant\n"
                + "• Ingredient Quality Upgrades";
        }

        if (completed.levelNumber == 2)
        {
            return "Unlocked for Level " + next.levelNumber + ":\n"
                + "• Fries orders return\n"
                + "• Carry capacity: " + next.carryCapacity;
        }

        if (completed.levelNumber == 3)
        {
            return "Level " + next.levelNumber + " — Final campaign challenge!\n"
                + "All previous unlocks remain available.";
        }

        return string.Empty;
    }

    public void Hide()
    {
        if (root != null)
            root.SetActive(false);
    }

    /// <summary>
    /// Prefab or prior builds may lack the unlock label; create it once under the panel.
    /// </summary>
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

        unlockLabel = CreateLabel(panel, "Unlocks", "", 16f, new Vector2(0f, -20f), new Vector2(400f, 72f));
        unlockLabel.color = new Color(0.95f, 0.88f, 0.55f, 1f);
        unlockLabel.gameObject.SetActive(false);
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
            return;

        LevelDirector.EnsureExists().ContinueToNextLevel();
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
        panelRt.sizeDelta = new Vector2(440f, 400f);
        Image inner = panel.GetComponent<Image>();
        inner.color = new Color(0.12f, 0.1f, 0.08f, 0.96f);
        if (panelBackgroundSprite != null)
            inner.sprite = panelBackgroundSprite;

        titleLabel = CreateLabel(panel.transform, "Title", "Level Complete!", 28f, new Vector2(0f, 150f), new Vector2(400f, 40f));
        detailLabel = CreateLabel(panel.transform, "Detail", "", 18f, new Vector2(0f, 112f), new Vector2(380f, 28f));

        GameObject starsGo = new GameObject("Stars", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        starsGo.transform.SetParent(panel.transform, false);
        RectTransform starsRt = starsGo.GetComponent<RectTransform>();
        starsRt.anchorMin = new Vector2(0.5f, 0.5f);
        starsRt.anchorMax = new Vector2(0.5f, 0.5f);
        starsRt.anchoredPosition = new Vector2(0f, 55f);
        starsRt.sizeDelta = new Vector2(200f, 64f);
        starsImage = starsGo.GetComponent<Image>();
        starsImage.preserveAspect = true;
        starsImage.raycastTarget = false;

        unlockLabel = CreateLabel(panel.transform, "Unlocks", "", 16f, new Vector2(0f, -20f), new Vector2(400f, 72f));
        unlockLabel.color = new Color(0.95f, 0.88f, 0.55f, 1f);
        unlockLabel.gameObject.SetActive(false);

        GameObject btnGo = new GameObject("ContinueButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(panel.transform, false);
        RectTransform btnRt = btnGo.GetComponent<RectTransform>();
        btnRt.anchorMin = new Vector2(0.5f, 0.5f);
        btnRt.anchorMax = new Vector2(0.5f, 0.5f);
        btnRt.anchoredPosition = new Vector2(0f, -140f);
        btnRt.sizeDelta = new Vector2(200f, 64f);
        continueImage = btnGo.GetComponent<Image>();
        continueImage.color = Color.white;
        if (continueButtonSprite != null)
            continueImage.sprite = continueButtonSprite;
        else
            continueImage.color = new Color(0.85f, 0.65f, 0.2f, 1f);
        continueButton = btnGo.GetComponent<Button>();
        continueButton.targetGraphic = continueImage;
        continueButton.onClick.AddListener(OnContinueClicked);

        continueLabel = CreateLabel(btnGo.transform, "ContinueLabel", "Continue", 22f, Vector2.zero, new Vector2(180f, 40f));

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
