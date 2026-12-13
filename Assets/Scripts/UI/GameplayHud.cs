using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Top-level HUD for money, satisfaction, pause, music, and retry.
/// Sprite fields are Inspector-assignable — do not hardcode asset references at runtime beyond Apply.
/// </summary>
public class GameplayHud : MonoBehaviour
{
    private const string MainMenuSceneName = "MainMenu";
    private const string HudSpriteSheetPath = "Assets/Sprites/Environment/Hud.png";
    private const string MusicButtonSpriteName = "Hud_16";
    private const string MoneyIconSpriteName = "Hud_45";

    [Header("Labels")]
    [SerializeField] private TextMeshProUGUI moneyText;
    [SerializeField] private TextMeshProUGUI satisfactionText;
    [SerializeField] private TextMeshProUGUI customerCountText;
    [SerializeField] private TextMeshProUGUI levelLabelText;
    [SerializeField] private TextMeshProUGUI onboardingHintText;
    [SerializeField] private TextMeshProUGUI patienceText;
    [SerializeField] private Image patienceFill;

    [Header("Status Bar")]
    [SerializeField] private RectTransform statusBar;
    [SerializeField] private Image statusBarBackgroundImage;
    [Tooltip("Background sprite for StatusBar (Hud_25).")]
    [SerializeField] private Sprite statusBarBackgroundSprite;
    [SerializeField] private float statusBarHeight = 200f;

    [Header("Money Text Background")]
    [SerializeField] private Image moneyTextBackgroundImage;
    [Tooltip("Background sprite for MoneyText (Hud_50).")]
    [SerializeField] private Sprite moneyTextBackgroundSprite;
    [SerializeField] private Image moneyIconImage;
    [Tooltip("Currency icon left of MoneyText (Hud_45).")]
    [SerializeField] private Sprite moneyIconSprite;

    [Header("Button Sprites")]
    [Tooltip("PauseButton sprite (Hud_8).")]
    [SerializeField] private Sprite pauseButtonSprite;
    [Tooltip("ResumeButton background sprite (Hud_25).")]
    [SerializeField] private Sprite resumeButtonSprite;
    [Tooltip("RetryButton sprite (Hud_13).")]
    [SerializeField] private Sprite retryButtonSprite;
    [Tooltip("Music button enabled sprite (Hud_16).")]
    [SerializeField] private Sprite musicOnSprite;
    [Tooltip("Optional Music Off sprite. Leave empty to reuse Music On with dimmed color.")]
    [SerializeField] private Sprite musicOffSprite;

    [Header("Buttons")]
    [SerializeField] private Button pauseButton;
    [SerializeField] private Image pauseButtonImage;
    [SerializeField] private Button musicButton;
    [SerializeField] private Image musicButtonImage;
    [SerializeField] private Button retryButton;
    [SerializeField] private Image retryButtonImage;

    [Header("Pause Panel")]
    [SerializeField] private GameObject pausePanel;
    [SerializeField] private Image pausePanelImage;
    [SerializeField] private Button resumeButton;
    [SerializeField] private Image resumeButtonImage;

    [Header("Audio Sources (optional overrides)")]
    [SerializeField] private AudioSource musicSource;
    [SerializeField] private AudioSource sfxSource;

    private TextMeshProUGUI pauseTitleLabel;
    private TextMeshProUGUI soundHeaderLabel;
    private TextMeshProUGUI resumeLabel;
    private TextMeshProUGUI pauseRetryLabel;
    private TextMeshProUGUI musicToggleLabel;
    private TextMeshProUGUI mainMenuLabel;
    private Button pauseRetryButton;
    private Button musicToggleButton;
    private Button mainMenuButton;

    private bool listenersBound;
    private bool audioHooked;
    private static readonly Color DimmedButtonColor = new Color(1f, 1f, 1f, 0.45f);
    private static readonly Color PanelColor = new Color(0.07f, 0.22f, 0.34f, 0.96f);
    private static readonly Color AccentColor = new Color(0.95f, 0.72f, 0.18f, 1f);
    private static readonly Color SecondaryColor = new Color(0.14f, 0.38f, 0.48f, 1f);

    private void Awake()
    {
        LocalizationManager.EnsureExists();
        AudioSettingsManager.EnsureExists();
        KitchenCustomerPatienceHud.EnsureExists();
        MobileTouchControls.EnsureExists();
        EnsureStatusBar();
        DisableMoneyBackground();
        RemoveSatisfactionBackground();
        EnsureCustomerCountLabel();
        RemoveLevelObjectivesLabel();
        EnsureControlsBuilt();
        EnsureLevelLabel();
        EnsureOnboardingHint();
        EnsureMoneyCurrencyIcon();
        IngredientUpgradePanel.EnsureExists(transform);
        ApplyLayout();
        ApplyStaticSprites();
        BindListeners();
        HookAudioSettings();
        RefreshEnglishLabels();
        SyncControlVisuals();
    }

    private void OnEnable()
    {
        BindListeners();
        HookAudioSettings();
        DisableMoneyBackground();
        RemoveSatisfactionBackground();
        EnsureCustomerCountLabel();
        RemoveLevelObjectivesLabel();
        EnsureControlsBuilt();
        EnsureLevelLabel();
        EnsureOnboardingHint();
        EnsureMoneyCurrencyIcon();
        IngredientUpgradePanel.EnsureExists(transform);
        ApplyLayout();
        ApplyStaticSprites();
        RefreshEnglishLabels();
        SyncControlVisuals();
    }

    private void OnDestroy()
    {
        UnbindListeners();
        UnhookAudioSettings();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        ApplyLayout();
        ApplyStaticSprites();
    }
#endif

    private void Update()
    {
        GameSession session = GameSession.Instance;
        LocalizationManager fonts = LocalizationManager.EnsureExists();
        if (session != null)
        {
            if (moneyText != null)
                fonts.ApplyText(moneyText, "$" + session.Money.ToString("0.00"));
            if (satisfactionText != null)
                fonts.ApplyText(satisfactionText, "Happy: " + session.SatisfactionScore);
        }

        RefreshCustomerCount();
        RefreshLevelLabel();
        RefreshOnboardingHint();

        if (patienceText != null)
            patienceText.text = "";
        if (patienceFill != null)
        {
            patienceFill.fillAmount = 0f;
            patienceFill.enabled = false;
        }
    }

    private void RefreshCustomerCount()
    {
        if (customerCountText == null)
            return;

        LocalizationManager fonts = LocalizationManager.EnsureExists();

        LevelDirector director = LevelDirector.Instance;
        if (director == null || !director.LevelActive || director.TotalCustomersThisLevel <= 0)
        {
            fonts.ApplyText(customerCountText, "Customers: -/ -");
            return;
        }

        int arrived = director.CustomersSpawnedThisLevel;
        int total = director.TotalCustomersThisLevel;
        int onTheWay = director.RemainingCustomersToSpawn;
        if (onTheWay > 0)
        {
            fonts.ApplyText(
                customerCountText,
                "Customers: " + arrived + "/" + total + "  (" + onTheWay + " on the way)");
        }
        else
        {
            fonts.ApplyText(customerCountText, "Customers: " + arrived + "/" + total);
        }
    }

    private void RefreshLevelLabel()
    {
        if (levelLabelText == null)
            return;

        LocalizationManager fonts = LocalizationManager.EnsureExists();

        int levelNumber = 0;
        LevelDirector director = LevelDirector.Instance;
        if (director != null && director.CurrentDefinition != null)
            levelNumber = director.CurrentDefinition.levelNumber;
        else if (GameSession.Instance != null)
            levelNumber = GameSession.Instance.CurrentLevel;

        if (levelNumber <= 0)
        {
            fonts.ApplyText(levelLabelText, "");
            return;
        }

        fonts.ApplyText(levelLabelText, "LEVEL " + levelNumber);
    }

    private void EnsureCustomerCountLabel()
    {
        if (customerCountText == null)
        {
            if (statusBar == null)
                EnsureStatusBar();
            if (statusBar == null)
                return;

            Transform existing = statusBar.Find("CustomerCountText");
            if (existing != null)
                customerCountText = existing.GetComponent<TextMeshProUGUI>();

            if (customerCountText == null)
            {
                GameObject go = new GameObject("CustomerCountText", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
                go.transform.SetParent(statusBar, false);
                customerCountText = go.GetComponent<TextMeshProUGUI>();
                customerCountText.fontSize = 22f;
                customerCountText.alignment = TextAlignmentOptions.Center;
                customerCountText.color = new Color(0.95f, 0.95f, 0.9f, 1f);
                customerCountText.raycastTarget = false;
                customerCountText.text = "Customers: 0/0";
            }
        }

        ApplyCustomerCountLayout();
    }

    private void ApplyCustomerCountLayout()
    {
        if (customerCountText == null)
            return;

        RectTransform rt = customerCountText.rectTransform;
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition3D = new Vector3(0f, -45f, 0f);
        rt.sizeDelta = new Vector2(360f, 36f);
    }

    private void RemoveLevelObjectivesLabel()
    {
        if (statusBar == null)
            EnsureStatusBar();

        if (statusBar != null)
        {
            Transform existing = statusBar.Find("LevelObjectivesText");
            if (existing != null)
                Destroy(existing.gameObject);
        }
    }

    private void EnsureLevelLabel()
    {
        if (levelLabelText != null)
        {
            ApplyLevelLabelLayout();
            return;
        }

        Transform existing = transform.Find("LevelLabel");
        if (existing != null)
            levelLabelText = existing.GetComponent<TextMeshProUGUI>();

        if (levelLabelText == null)
        {
            GameObject go = new GameObject("LevelLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(transform, false);
            levelLabelText = go.GetComponent<TextMeshProUGUI>();
            levelLabelText.fontSize = 28f;
            levelLabelText.fontStyle = FontStyles.Bold;
            levelLabelText.alignment = TextAlignmentOptions.Center;
            levelLabelText.color = new Color(1f, 0.92f, 0.45f, 1f);
            levelLabelText.raycastTarget = false;
            levelLabelText.text = "";
        }

        ApplyLevelLabelLayout();
    }

    private void ApplyLevelLabelLayout()
    {
        if (levelLabelText == null)
            return;

        RectTransform labelRt = levelLabelText.rectTransform;
        labelRt.SetParent(transform, false);
        labelRt.anchorMin = new Vector2(1f, 1f);
        labelRt.anchorMax = new Vector2(1f, 1f);
        labelRt.pivot = new Vector2(0.5f, 0.5f);
        labelRt.anchoredPosition3D = new Vector3(-470f, -100f, 0f);
        labelRt.sizeDelta = new Vector2(160f, 36f);
    }

    private void EnsureOnboardingHint()
    {
        if (onboardingHintText == null)
        {
            Transform existing = transform.Find("OnboardingHint");
            if (existing != null)
                onboardingHintText = existing.GetComponent<TextMeshProUGUI>();
        }

        if (onboardingHintText == null)
        {
            GameObject go = new GameObject(
                "OnboardingHint", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(transform, false);
            onboardingHintText = go.GetComponent<TextMeshProUGUI>();
            onboardingHintText.fontSize = 20f;
            onboardingHintText.fontStyle = FontStyles.Bold;
            onboardingHintText.alignment = TextAlignmentOptions.Center;
            onboardingHintText.color = new Color(1f, 0.93f, 0.55f, 0.95f);
            onboardingHintText.raycastTarget = false;
            onboardingHintText.text = "";
        }

        RectTransform rt = onboardingHintText.rectTransform;
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 28f);
        rt.sizeDelta = new Vector2(900f, 48f);
    }

    private void RefreshOnboardingHint()
    {
        if (onboardingHintText == null)
            return;

        LocalizationManager fonts = LocalizationManager.EnsureExists();

        LevelDirector director = LevelDirector.Instance;
        if (director == null)
        {
            fonts.ApplyText(onboardingHintText, "");
            return;
        }

        fonts.ApplyText(onboardingHintText, director.BuildOnboardingHint());
    }

    private void EnsureStatusBar()
    {
        if (statusBar != null)
            return;

        Transform existing = transform.Find("StatusBar");
        if (existing == null)
        {
            // Prefab may nest StatusBar under SafeArea.
            RectTransform[] rts = GetComponentsInChildren<RectTransform>(true);
            for (int i = 0; i < rts.Length; i++)
            {
                if (rts[i] != null && rts[i].name == "StatusBar")
                {
                    existing = rts[i];
                    break;
                }
            }
        }

        if (existing != null)
        {
            statusBar = existing as RectTransform;
            statusBarBackgroundImage = existing.GetComponent<Image>();
            return;
        }

        GameObject go = new GameObject("StatusBar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(transform, false);
        statusBar = go.GetComponent<RectTransform>();
        statusBarBackgroundImage = go.GetComponent<Image>();
        statusBarBackgroundImage.color = new Color(0.05f, 0.12f, 0.18f, 0.85f);
        statusBarBackgroundImage.raycastTarget = false;
    }

    private void DisableMoneyBackground()
    {
        if (moneyTextBackgroundImage != null)
            moneyTextBackgroundImage.enabled = false;
    }

    private void RemoveSatisfactionBackground()
    {
        if (statusBar == null)
            return;
        Transform existing = statusBar.Find("SatisfactionBackground");
        if (existing != null)
            Destroy(existing.gameObject);
    }

    private void ApplyLayout()
    {
        if (statusBar == null)
            return;

        // Fixed StatusBar box: pos (280,-50,0), size 500x200, scale 1.
        statusBar.localScale = Vector3.one;
        statusBar.anchorMin = new Vector2(0f, 1f);
        statusBar.anchorMax = new Vector2(0f, 1f);
        statusBar.pivot = new Vector2(0f, 1f);
        statusBar.anchoredPosition3D = new Vector3(30f, -50f, 0f);
        statusBar.sizeDelta = new Vector2(500f, 200f);
        statusBarHeight = 200f;

        ApplyMoneyRowLayout();
        ApplySatisfactionTextLayout();
    }

    private void ApplyMoneyRowLayout()
    {
        if (statusBar == null)
            return;

        Transform row = statusBar.Find("MoneyRow");
        if (row == null && moneyText != null)
        {
            Transform parent = moneyText.transform.parent;
            if (parent != null && parent.name == "MoneyRow")
                row = parent;
        }

        if (row == null)
            return;

        RectTransform rowRt = row as RectTransform;
        // Stretch anchors (unchanged): Left/Right/Top/Bottom map to offsetMin/offsetMax.
        rowRt.anchorMin = Vector2.zero;
        rowRt.anchorMax = Vector2.one;
        rowRt.pivot = new Vector2(0.5f, 0.5f);
        rowRt.anchoredPosition3D = new Vector3(0f, 0f, 0f);
        // Left=89, Bottom=79, Right=211, Top=85
        rowRt.offsetMin = new Vector2(89f, 79f);
        rowRt.offsetMax = new Vector2(-211f, -85f);
    }

    private void ApplySatisfactionTextLayout()
    {
        if (satisfactionText == null)
            return;

        RectTransform rt = satisfactionText.rectTransform;
        if (statusBar != null && rt.parent != statusBar)
            rt.SetParent(statusBar, false);

        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition3D = new Vector3(0f, 0f, 0f);
        // Left=173.5, Top=48, Right=126.5, Bottom=-22
        rt.offsetMin = new Vector2(173.5f, -22f);
        rt.offsetMax = new Vector2(-126.5f, -48f);
    }

    private void EnsureMoneyCurrencyIcon()
    {
        if (moneyText == null)
            return;

        if (statusBar == null)
            EnsureStatusBar();
        if (statusBar == null)
            return;

        if (moneyIconSprite == null)
            moneyIconSprite = LoadHudSprite(MoneyIconSpriteName);

        Transform row = statusBar.Find("MoneyRow");
        RectTransform rowRt;
        if (row == null)
        {
            GameObject rowGo = new GameObject("MoneyRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            rowGo.transform.SetParent(statusBar, false);
            rowRt = rowGo.GetComponent<RectTransform>();

            HorizontalLayoutGroup h = rowGo.GetComponent<HorizontalLayoutGroup>();
            h.spacing = 6f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = false;
            h.childControlHeight = false;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            h.padding = new RectOffset(0, 0, 0, 0);

            moneyText.rectTransform.SetParent(rowRt, false);
        }
        else
        {
            rowRt = row as RectTransform;
            if (moneyText.transform.parent != rowRt)
                moneyText.rectTransform.SetParent(rowRt, false);
        }

        ApplyMoneyRowLayout();

        RectTransform moneyRt = moneyText.rectTransform;
        // Point anchors so sizeDelta is true Width×Height (200×36).
        moneyRt.anchorMin = new Vector2(0f, 0.5f);
        moneyRt.anchorMax = new Vector2(0f, 0.5f);
        moneyRt.pivot = new Vector2(0f, 0.5f);
        moneyRt.anchoredPosition = Vector2.zero;
        moneyRt.sizeDelta = new Vector2(200f, 36f);

        if (moneyIconImage == null)
        {
            Transform existingIcon = rowRt.Find("MoneyIcon");
            if (existingIcon != null)
                moneyIconImage = existingIcon.GetComponent<Image>();
        }

        if (moneyIconImage == null)
        {
            GameObject iconGo = new GameObject("MoneyIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement));
            iconGo.transform.SetParent(rowRt, false);
            iconGo.transform.SetSiblingIndex(0);
            LayoutElement le = iconGo.GetComponent<LayoutElement>();
            le.preferredWidth = 32f;
            le.preferredHeight = 32f;
            moneyIconImage = iconGo.GetComponent<Image>();
            moneyIconImage.preserveAspect = true;
            moneyIconImage.raycastTarget = false;
        }
        else
        {
            moneyIconImage.transform.SetSiblingIndex(0);
        }

        if (moneyIconSprite != null)
        {
            moneyIconImage.sprite = moneyIconSprite;
            moneyIconImage.color = Color.white;
            moneyIconImage.enabled = true;
        }

        ApplySatisfactionTextLayout();
    }

    private void EnsureControlsBuilt()
    {
        Transform stripTransform = transform.Find("HudControls");
        GameObject strip;
        if (stripTransform != null)
            strip = stripTransform.gameObject;
        else
        {
            strip = new GameObject("HudControls", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            strip.transform.SetParent(transform, false);
        }

        RectTransform stripRt = strip.GetComponent<RectTransform>();
        stripRt.anchorMin = new Vector2(1f, 1f);
        stripRt.anchorMax = new Vector2(1f, 1f);
        stripRt.pivot = new Vector2(1f, 1f);
        stripRt.anchoredPosition = new Vector2(-74f, -74f);
        stripRt.sizeDelta = new Vector2(280f, 64f);

        HorizontalLayoutGroup layout = strip.GetComponent<HorizontalLayoutGroup>();
        if (layout != null)
        {
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.MiddleRight;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
        }

        if (pauseButton == null)
            CreateControlButton(strip.transform, "PauseButton", out pauseButton, out pauseButtonImage);
        if (musicButton == null)
            CreateControlButton(strip.transform, "MusicButton", out musicButton, out musicButtonImage);
        if (retryButton == null)
            CreateControlButton(strip.transform, "RetryButton", out retryButton, out retryButtonImage);

        // Remove legacy SoundButton / AnimToggle from HUD strip (not used on Pause Menu either).
        Transform legacySound = strip.transform.Find("SoundButton");
        if (legacySound != null)
            DestroyImmediate(legacySound.gameObject);
        Transform legacyAnimHud = strip.transform.Find("AnimToggleButton");
        if (legacyAnimHud != null)
            DestroyImmediate(legacyAnimHud.gameObject);

        if (pauseButtonImage == null && pauseButton != null)
            pauseButtonImage = pauseButton.GetComponent<Image>();
        if (musicButtonImage == null && musicButton != null)
            musicButtonImage = musicButton.GetComponent<Image>();
        if (retryButtonImage == null && retryButton != null)
            retryButtonImage = retryButton.GetComponent<Image>();

        EnsurePausePanel();
    }

    private void EnsurePausePanel()
    {
        if (pausePanel != null && pausePanel.transform.Find("PauseCard") != null)
        {
            CachePauseRefs();
            return;
        }

        // Remove stale/simple pause panels (Destroy is deferred — clear all names immediately).
        if (pausePanel != null)
        {
            DestroyImmediate(pausePanel);
            pausePanel = null;
        }

        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (child != null && child.name == "PausePanel")
                DestroyImmediate(child.gameObject);
        }

        pausePanel = new GameObject("PausePanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        pausePanel.transform.SetParent(transform, false);
        RectTransform panelRt = pausePanel.GetComponent<RectTransform>();
        panelRt.anchorMin = Vector2.zero;
        panelRt.anchorMax = Vector2.one;
        panelRt.offsetMin = Vector2.zero;
        panelRt.offsetMax = Vector2.zero;
        pausePanelImage = pausePanel.GetComponent<Image>();
        pausePanelImage.color = new Color(0.01f, 0.05f, 0.1f, 0.72f);
        pausePanelImage.raycastTarget = true;

        GameObject card = new GameObject("PauseCard", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        card.transform.SetParent(pausePanel.transform, false);
        RectTransform cardRt = card.GetComponent<RectTransform>();
        cardRt.anchorMin = new Vector2(0.5f, 0.5f);
        cardRt.anchorMax = new Vector2(0.5f, 0.5f);
        cardRt.pivot = new Vector2(0.5f, 0.5f);
        cardRt.anchoredPosition = Vector2.zero;
        cardRt.sizeDelta = new Vector2(420f, 520f);
        Image cardImage = card.GetComponent<Image>();
        cardImage.color = PanelColor;
        cardImage.raycastTarget = true;

        VerticalLayoutGroup vlg = card.GetComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(28, 28, 28, 28);
        vlg.spacing = 12f;
        vlg.childAlignment = TextAnchor.UpperCenter;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        ContentSizeFitter fitter = card.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        pauseTitleLabel = CreatePauseLabel(card.transform, "Title", 34f, FontStyles.Bold, AccentColor);
        resumeButton = CreatePauseButton(card.transform, "ResumeButton", AccentColor, out resumeButtonImage, out resumeLabel);
        pauseRetryButton = CreatePauseButton(card.transform, "PauseRetryButton", SecondaryColor, out _, out pauseRetryLabel);

        soundHeaderLabel = CreatePauseLabel(card.transform, "SoundHeader", 18f, FontStyles.Bold, new Color(0.75f, 0.9f, 0.95f, 1f));
        musicToggleButton = CreatePauseButton(card.transform, "MusicToggleButton", SecondaryColor, out _, out musicToggleLabel);
        mainMenuButton = CreatePauseButton(card.transform, "MainMenuButton", new Color(0.45f, 0.18f, 0.16f, 1f), out _, out mainMenuLabel);

        pausePanel.SetActive(false);
        CachePauseRefs();
        RemoveLanguageControls();
        RemoveAnimToggleControls();
    }

    private void CachePauseRefs()
    {
        if (pausePanel == null)
            return;

        Transform card = pausePanel.transform.Find("PauseCard");
        if (card == null)
            return;

        if (pauseTitleLabel == null)
        {
            Transform t = card.Find("Title");
            if (t != null) pauseTitleLabel = t.GetComponent<TextMeshProUGUI>();
        }
        if (resumeButton == null)
        {
            Transform t = card.Find("ResumeButton");
            if (t != null)
            {
                resumeButton = t.GetComponent<Button>();
                resumeButtonImage = t.GetComponent<Image>();
                Transform label = t.Find("Label");
                if (label != null) resumeLabel = label.GetComponent<TextMeshProUGUI>();
            }
        }
        if (pauseRetryButton == null)
        {
            Transform t = card.Find("PauseRetryButton");
            if (t != null)
            {
                pauseRetryButton = t.GetComponent<Button>();
                Transform label = t.Find("Label");
                if (label != null) pauseRetryLabel = label.GetComponent<TextMeshProUGUI>();
            }
        }
        if (musicToggleButton == null)
        {
            Transform t = card.Find("MusicToggleButton");
            if (t != null)
            {
                musicToggleButton = t.GetComponent<Button>();
                Transform label = t.Find("Label");
                if (label != null) musicToggleLabel = label.GetComponent<TextMeshProUGUI>();
            }
        }
        if (mainMenuButton == null)
        {
            Transform t = card.Find("MainMenuButton");
            if (t != null)
            {
                mainMenuButton = t.GetComponent<Button>();
                Transform label = t.Find("Label");
                if (label != null) mainMenuLabel = label.GetComponent<TextMeshProUGUI>();
            }
        }
        if (pausePanelImage == null)
            pausePanelImage = pausePanel.GetComponent<Image>();

        RemoveLanguageControls();
        RemoveAnimToggleControls();
    }

    private void RemoveLanguageControls()
    {
        if (pausePanel == null)
            return;

        Transform card = pausePanel.transform.Find("PauseCard");
        if (card == null)
            return;

        Transform lang = card.Find("LanguageButton");
        if (lang != null)
            Destroy(lang.gameObject);
    }

    private void RemoveAnimToggleControls()
    {
        if (pausePanel == null)
            return;

        Transform card = pausePanel.transform.Find("PauseCard");
        if (card == null)
            return;

        Transform anim = card.Find("AnimToggleButton");
        if (anim != null)
            Destroy(anim.gameObject);
    }

    private static TextMeshProUGUI CreatePauseLabel(Transform parent, string name, float size, FontStyles style, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        LayoutElement le = go.GetComponent<LayoutElement>();
        le.preferredHeight = size + 12f;
        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.fontSize = size;
        tmp.fontStyle = style;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = color;
        tmp.raycastTarget = false;
        tmp.text = name;
        return tmp;
    }

    private static Button CreatePauseButton(Transform parent, string name, Color color, out Image image, out TextMeshProUGUI label)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        LayoutElement le = go.GetComponent<LayoutElement>();
        le.preferredHeight = 52f;
        image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = true;
        Button button = go.GetComponent<Button>();
        button.targetGraphic = image;

        GameObject labelGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        labelGo.transform.SetParent(go.transform, false);
        RectTransform labelRt = labelGo.GetComponent<RectTransform>();
        labelRt.anchorMin = Vector2.zero;
        labelRt.anchorMax = Vector2.one;
        labelRt.offsetMin = new Vector2(8f, 4f);
        labelRt.offsetMax = new Vector2(-8f, -4f);
        label = labelGo.GetComponent<TextMeshProUGUI>();
        label.fontSize = 22f;
        label.alignment = TextAlignmentOptions.Center;
        label.color = Color.white;
        label.raycastTarget = false;
        label.text = name;
        return button;
    }

    private static void CreateControlButton(Transform parent, string name, out Button button, out Image image)
    {
        Transform existing = parent.Find(name);
        GameObject go;
        if (existing != null)
            go = existing.gameObject;
        else
        {
            go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
        }

        LayoutElement le = go.GetComponent<LayoutElement>();
        if (le == null)
            le = go.AddComponent<LayoutElement>();
        le.preferredWidth = 56f;
        le.preferredHeight = 56f;

        image = go.GetComponent<Image>();
        if (image == null)
            image = go.AddComponent<Image>();
        image.color = Color.white;
        image.preserveAspect = true;
        image.raycastTarget = true;

        button = go.GetComponent<Button>();
        if (button == null)
            button = go.AddComponent<Button>();
        button.targetGraphic = image;
    }

    private void BindListeners()
    {
        if (listenersBound)
            return;

        if (pauseButton != null)
            pauseButton.onClick.AddListener(OnPauseClicked);
        if (resumeButton != null)
            resumeButton.onClick.AddListener(OnResumeClicked);
        if (musicButton != null)
            musicButton.onClick.AddListener(OnMusicClicked);
        if (retryButton != null)
            retryButton.onClick.AddListener(OnRetryClicked);
        if (pauseRetryButton != null)
            pauseRetryButton.onClick.AddListener(OnRetryClicked);
        if (musicToggleButton != null)
            musicToggleButton.onClick.AddListener(OnMusicClicked);
        if (mainMenuButton != null)
            mainMenuButton.onClick.AddListener(OnMainMenuClicked);

        AudioSettingsManager audio = AudioSettingsManager.EnsureExists();
        if (sfxSource != null)
            audio.SetSfxSource(sfxSource);

        listenersBound = true;
    }

    private void UnbindListeners()
    {
        if (!listenersBound)
            return;
        if (pauseButton != null)
            pauseButton.onClick.RemoveListener(OnPauseClicked);
        if (resumeButton != null)
            resumeButton.onClick.RemoveListener(OnResumeClicked);
        if (musicButton != null)
            musicButton.onClick.RemoveListener(OnMusicClicked);
        if (retryButton != null)
            retryButton.onClick.RemoveListener(OnRetryClicked);
        if (pauseRetryButton != null)
            pauseRetryButton.onClick.RemoveListener(OnRetryClicked);
        if (musicToggleButton != null)
            musicToggleButton.onClick.RemoveListener(OnMusicClicked);
        if (mainMenuButton != null)
            mainMenuButton.onClick.RemoveListener(OnMainMenuClicked);
        listenersBound = false;
    }

    private void HookAudioSettings()
    {
        if (audioHooked)
            return;
        AudioSettingsManager.EnsureExists().SettingsChanged += HandleAudioSettingsChanged;
        audioHooked = true;
    }

    private void UnhookAudioSettings()
    {
        if (!audioHooked)
            return;
        if (AudioSettingsManager.Instance != null)
            AudioSettingsManager.Instance.SettingsChanged -= HandleAudioSettingsChanged;
        audioHooked = false;
    }

    private void HandleAudioSettingsChanged()
    {
        SyncControlVisuals();
    }

    private void RefreshEnglishLabels()
    {
        LocalizationManager fonts = LocalizationManager.EnsureExists();
        if (pauseTitleLabel != null)
            fonts.ApplyText(pauseTitleLabel, "Pause");
        if (soundHeaderLabel != null)
            fonts.ApplyText(soundHeaderLabel, "Sound");
        if (resumeLabel != null)
            fonts.ApplyText(resumeLabel, "Resume");
        if (pauseRetryLabel != null)
            fonts.ApplyText(pauseRetryLabel, "Retry");
        if (mainMenuLabel != null)
            fonts.ApplyText(mainMenuLabel, "Main Menu");
        RefreshSoundToggleLabels();
        RemoveLanguageControls();
        RemoveAnimToggleControls();
    }

    private void RefreshSoundToggleLabels()
    {
        LocalizationManager fonts = LocalizationManager.EnsureExists();
        AudioSettingsManager audio = AudioSettingsManager.EnsureExists();
        if (musicToggleLabel != null)
        {
            string state = audio.MusicEnabled ? "ON" : "OFF";
            fonts.ApplyText(musicToggleLabel, "Music: " + state);
        }
    }

    private void OnPauseClicked()
    {
        GameOverUI gameOver = GameOverUI.Instance;
        if (gameOver != null && gameOver.IsVisible)
            return;

        GamePauseController.EnsureExists().Pause();
        if (pausePanel != null)
            pausePanel.SetActive(true);
        RefreshEnglishLabels();
        SyncControlVisuals();
    }

    private void OnResumeClicked()
    {
        if (pausePanel != null)
            pausePanel.SetActive(false);
        GamePauseController.EnsureExists().Resume();
        SyncControlVisuals();
    }

    private void OnMusicClicked()
    {
        AudioSettingsManager.EnsureExists().ToggleMusic();
        SyncControlVisuals();
    }

    private void OnRetryClicked()
    {
        if (pausePanel != null)
            pausePanel.SetActive(false);
        GamePauseController.EnsureExists().Resume();
        LevelDirector.EnsureExists().RestartCurrentLevel();
        SyncControlVisuals();
    }

    private void OnMainMenuClicked()
    {
        if (pausePanel != null)
            pausePanel.SetActive(false);

        // Restore gameplay time before the fade so Time.timeScale is never stuck at 0.
        GamePauseController.EnsureExists().Resume();
        CampaignEntry.ClearPendingStartNewGame();

        // Drop persistent gameplay HUD so it cannot overlay MainMenu.
        HudPersistence.TearDownForMainMenu();

        // Clear any stuck fader state, then return home without starting a campaign.
        SceneFader fader = SceneFader.EnsureExists();
        if (fader.IsTransitioning)
            fader.CancelTransition();
        fader.FadeToScene(MainMenuSceneName, null);
    }

    private void ApplyStaticSprites()
    {
        if (musicOnSprite == null || musicOnSprite.name != MusicButtonSpriteName)
        {
            Sprite hud16 = LoadHudSprite(MusicButtonSpriteName);
            if (hud16 != null)
                musicOnSprite = hud16;
        }

        if (moneyIconSprite == null || moneyIconSprite.name != MoneyIconSpriteName)
        {
            Sprite hud45 = LoadHudSprite(MoneyIconSpriteName);
            if (hud45 != null)
                moneyIconSprite = hud45;
        }

        if (statusBarBackgroundImage != null && statusBarBackgroundSprite != null)
            statusBarBackgroundImage.sprite = statusBarBackgroundSprite;

        if (pauseButtonImage != null && pauseButtonSprite != null)
            pauseButtonImage.sprite = pauseButtonSprite;

        if (resumeButtonImage != null && resumeButtonSprite != null)
            resumeButtonImage.sprite = resumeButtonSprite;

        if (retryButtonImage != null && retryButtonSprite != null)
            retryButtonImage.sprite = retryButtonSprite;

        if (musicButtonImage != null && musicOnSprite != null)
            musicButtonImage.sprite = musicOnSprite;

        if (moneyIconImage != null && moneyIconSprite != null)
        {
            moneyIconImage.sprite = moneyIconSprite;
            moneyIconImage.enabled = true;
        }
    }

    private void SyncControlVisuals()
    {
        AudioSettingsManager audio = AudioSettingsManager.EnsureExists();

        if (pauseButtonImage != null && pauseButtonSprite != null)
            pauseButtonImage.sprite = pauseButtonSprite;

        if (resumeButtonImage != null && resumeButtonSprite != null)
            resumeButtonImage.sprite = resumeButtonSprite;

        if (retryButtonImage != null && retryButtonSprite != null)
            retryButtonImage.sprite = retryButtonSprite;

        ApplyToggleVisual(musicButtonImage, audio.MusicEnabled, musicOnSprite, musicOffSprite);
        RefreshSoundToggleLabels();
        ApplyLevelLabelLayout();
        ApplyLayout();
    }

    private static Sprite LoadHudSprite(string spriteName)
    {
        if (string.IsNullOrEmpty(spriteName))
            return null;

#if UNITY_EDITOR
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(HudSpriteSheetPath);
        if (assets != null)
        {
            for (int i = 0; i < assets.Length; i++)
            {
                Sprite sprite = assets[i] as Sprite;
                if (sprite != null && sprite.name == spriteName)
                    return sprite;
            }
        }
#endif
        Sprite[] loaded = Resources.FindObjectsOfTypeAll<Sprite>();
        for (int i = 0; i < loaded.Length; i++)
        {
            if (loaded[i] != null && loaded[i].name == spriteName)
                return loaded[i];
        }

        return null;
    }

    private static void ApplyToggleVisual(Image image, bool enabled, Sprite onSprite, Sprite offSprite)
    {
        if (image == null)
            return;

        if (enabled)
        {
            if (onSprite != null)
                image.sprite = onSprite;
            image.color = Color.white;
            return;
        }

        if (offSprite != null)
        {
            image.sprite = offSprite;
            image.color = Color.white;
        }
        else
        {
            if (onSprite != null)
                image.sprite = onSprite;
            image.color = DimmedButtonColor;
        }
    }
}
