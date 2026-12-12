using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Top-level HUD for money, satisfaction, pause, SFX, and retry.
/// Sprite fields are Inspector-assignable — do not hardcode asset references at runtime beyond Apply.
/// </summary>
public class GameplayHud : MonoBehaviour
{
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

    [Header("Button Sprites")]
    [Tooltip("PauseButton sprite (Hud_8).")]
    [SerializeField] private Sprite pauseButtonSprite;
    [Tooltip("ResumeButton background sprite (Hud_25).")]
    [SerializeField] private Sprite resumeButtonSprite;
    [Tooltip("RetryButton sprite (Hud_13).")]
    [SerializeField] private Sprite retryButtonSprite;
    [Tooltip("Music button enabled sprite (Hud_7).")]
    [SerializeField] private Sprite musicOnSprite;
    [Tooltip("Optional Music Off sprite. Leave empty to reuse Music On with dimmed color.")]
    [SerializeField] private Sprite musicOffSprite;
    [Tooltip("Sound button enabled sprite (Hud_16).")]
    [SerializeField] private Sprite soundOnSprite;
    [Tooltip("Optional Sound Off sprite. Leave empty to reuse Sound On with dimmed color.")]
    [SerializeField] private Sprite soundOffSprite;

    [Header("Buttons")]
    [SerializeField] private Button pauseButton;
    [SerializeField] private Image pauseButtonImage;
    [SerializeField] private Button soundButton;
    [SerializeField] private Image soundButtonImage;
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

    private bool listenersBound;
    private static readonly Color DimmedButtonColor = new Color(1f, 1f, 1f, 0.45f);

    private void Awake()
    {
        EnsureStatusBar();
        DisableMoneyBackground();
        RemoveSatisfactionBackground();
        EnsureCustomerCountLabel();
        RemoveLevelObjectivesLabel();
        EnsureControlsBuilt();
        EnsureLevelLabel();
        EnsureOnboardingHint();
        RemoveMusicButton();
        IngredientUpgradePanel.EnsureExists(transform);
        ApplyLayout();
        ApplyStaticSprites();
        BindListeners();
        SyncControlVisuals();
    }

    private void OnEnable()
    {
        BindListeners();
        DisableMoneyBackground();
        RemoveSatisfactionBackground();
        EnsureCustomerCountLabel();
        RemoveLevelObjectivesLabel();
        EnsureControlsBuilt();
        EnsureLevelLabel();
        EnsureOnboardingHint();
        RemoveMusicButton();
        IngredientUpgradePanel.EnsureExists(transform);
        ApplyLayout();
        ApplyStaticSprites();
        SyncControlVisuals();
    }

    private void OnDestroy()
    {
        UnbindListeners();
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
        if (session != null)
        {
            if (moneyText != null)
                moneyText.text = "$" + session.Money.ToString("0.00");
            if (satisfactionText != null)
                satisfactionText.text = "Happy: " + session.SatisfactionScore;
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

        LevelDirector director = LevelDirector.Instance;
        if (director == null || !director.LevelActive || director.TotalCustomersThisLevel <= 0)
        {
            customerCountText.text = "Customers: -/ -";
            return;
        }

        int arrived = director.CustomersSpawnedThisLevel;
        int total = director.TotalCustomersThisLevel;
        int onTheWay = director.RemainingCustomersToSpawn;
        if (onTheWay > 0)
            customerCountText.text = "Customers: " + arrived + "/" + total + "  (" + onTheWay + " on the way)";
        else
            customerCountText.text = "Customers: " + arrived + "/" + total;
    }

    private void RefreshLevelLabel()
    {
        if (levelLabelText == null)
            return;

        int levelNumber = 0;
        LevelDirector director = LevelDirector.Instance;
        if (director != null && director.CurrentDefinition != null)
            levelNumber = director.CurrentDefinition.levelNumber;
        else if (GameSession.Instance != null)
            levelNumber = GameSession.Instance.CurrentLevel;

        if (levelNumber <= 0)
        {
            levelLabelText.text = "";
            return;
        }

        levelLabelText.text = "LEVEL " + levelNumber;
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

        // Clear obsolete serialized reference without touching completion logic.
    }

    private void RemoveMusicButton()
    {
        Transform stripTransform = transform.Find("HudControls");
        if (stripTransform != null)
        {
            Transform music = stripTransform.Find("MusicButton");
            if (music != null)
                Destroy(music.gameObject);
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
        labelRt.anchoredPosition3D = new Vector3(-490f, -100f, 0f);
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
        // Sit above StationActionPanel (anchored near y=16, height ~144).
        rt.anchoredPosition3D = new Vector3(0f, 170f, 0f);
        rt.sizeDelta = new Vector2(720f, 40f);
    }

    private void RefreshOnboardingHint()
    {
        if (onboardingHintText == null)
            return;

        LevelDirector director = LevelDirector.Instance;
        if (director == null)
        {
            onboardingHintText.text = "";
            return;
        }

        onboardingHintText.text = director.BuildOnboardingHint();
    }

    private void EnsureStatusBar()
    {
        if (statusBar == null && moneyText != null)
        {
            Transform parent = moneyText.transform.parent;
            if (parent != null && parent.name == "StatusBar")
                statusBar = parent as RectTransform;
        }

        if (statusBar == null)
            return;

        if (statusBarBackgroundImage == null)
            statusBarBackgroundImage = statusBar.GetComponent<Image>();
        if (statusBarBackgroundImage == null)
            statusBarBackgroundImage = statusBar.gameObject.AddComponent<Image>();

        statusBarBackgroundImage.raycastTarget = false;
        statusBarBackgroundImage.preserveAspect = false;
        statusBarBackgroundImage.type = Image.Type.Sliced;
        statusBarBackgroundImage.color = Color.white;
    }

    private void DisableMoneyBackground()
    {
        if (moneyText == null)
            return;

        // Keep the TMP label; strip/disable any background visual on or under MoneyText.
        Image selfImage = moneyText.GetComponent<Image>();
        if (selfImage != null)
            selfImage.enabled = false;

        Transform existing = moneyText.transform.Find("TextBackground");
        if (existing != null)
        {
            moneyTextBackgroundImage = existing.GetComponent<Image>();
            if (moneyTextBackgroundImage != null)
                moneyTextBackgroundImage.enabled = false;
            existing.gameObject.SetActive(false);
        }
        else if (moneyTextBackgroundImage != null)
        {
            moneyTextBackgroundImage.enabled = false;
        }
    }

    private void RemoveSatisfactionBackground()
    {
        if (satisfactionText == null)
            return;

        Image selfImage = satisfactionText.GetComponent<Image>();
        if (selfImage != null)
            selfImage.enabled = false;

        Transform existing = satisfactionText.transform.Find("TextBackground");
        if (existing != null)
        {
            Image img = existing.GetComponent<Image>();
            if (img != null)
                img.enabled = false;
            existing.gameObject.SetActive(false);
        }
    }

    private void ApplyLayout()
    {
        if (statusBar != null)
        {
            Vector2 size = statusBar.sizeDelta;
            size.y = statusBarHeight;
            statusBar.sizeDelta = size;
        }

        // MoneyText: modest shift right (+12) and lower (+10 top inset) vs prior layout.
        if (moneyText != null)
        {
            RectTransform rt = moneyText.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(65f, -63f);
            rt.offsetMax = new Vector2(65f, -73f);
            rt.anchoredPosition3D = new Vector3(rt.anchoredPosition.x, rt.anchoredPosition.y, 0f);
        }

        // SatisfactionText: Left 68, Top 48, Right -21.5, Bottom -22 (stretch).
        if (satisfactionText != null)
        {
            RectTransform rt = satisfactionText.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            const float left = 68f;
            const float right = -21.5f;
            const float top = 48f;
            const float bottom = -22f;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            rt.anchoredPosition3D = new Vector3(rt.anchoredPosition.x, rt.anchoredPosition.y, 0f);
        }

        ApplyCustomerCountLayout();

        Transform stripTransform = transform.Find("HudControls");
        if (stripTransform != null)
        {
            RectTransform stripRt = stripTransform as RectTransform;
            stripRt.anchorMin = new Vector2(1f, 1f);
            stripRt.anchorMax = new Vector2(1f, 1f);
            stripRt.pivot = new Vector2(1f, 1f);
            stripRt.anchoredPosition3D = new Vector3(-154f, -24f, 0f);
            stripRt.sizeDelta = new Vector2(200f, 64f);
        }

        ApplyLevelLabelLayout();
    }

    private void EnsureControlsBuilt()
    {
        RectTransform parent = transform as RectTransform;
        if (parent == null)
            return;

        Transform stripTransform = transform.Find("HudControls");
        GameObject strip;
        if (stripTransform != null)
            strip = stripTransform.gameObject;
        else
        {
            strip = new GameObject("HudControls", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            strip.transform.SetParent(transform, false);
            RectTransform stripRt = strip.GetComponent<RectTransform>();
            stripRt.anchorMin = new Vector2(1f, 1f);
            stripRt.anchorMax = new Vector2(1f, 1f);
            stripRt.pivot = new Vector2(1f, 1f);
            stripRt.anchoredPosition3D = new Vector3(-154f, -24f, 0f);
            stripRt.sizeDelta = new Vector2(280f, 64f);
            HorizontalLayoutGroup layout = strip.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.MiddleRight;
            layout.childControlWidth = false;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
        }

        if (pauseButton == null)
            CreateControlButton(strip.transform, "PauseButton", out pauseButton, out pauseButtonImage);
        if (soundButton == null)
            CreateControlButton(strip.transform, "SoundButton", out soundButton, out soundButtonImage);
        if (retryButton == null)
            CreateControlButton(strip.transform, "RetryButton", out retryButton, out retryButtonImage);

        if (pauseButtonImage == null && pauseButton != null)
            pauseButtonImage = pauseButton.GetComponent<Image>();
        if (soundButtonImage == null && soundButton != null)
            soundButtonImage = soundButton.GetComponent<Image>();
        if (retryButtonImage == null && retryButton != null)
            retryButtonImage = retryButton.GetComponent<Image>();

        RemoveMusicButton();

        if (pausePanel == null)
        {
            pausePanel = new GameObject("PausePanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            pausePanel.transform.SetParent(transform, false);
            RectTransform panelRt = pausePanel.GetComponent<RectTransform>();
            panelRt.anchorMin = Vector2.zero;
            panelRt.anchorMax = Vector2.one;
            panelRt.offsetMin = Vector2.zero;
            panelRt.offsetMax = Vector2.zero;
            pausePanelImage = pausePanel.GetComponent<Image>();
            pausePanelImage.color = new Color(0f, 0f, 0f, 0.55f);
            pausePanelImage.raycastTarget = true;

            GameObject resumeGo = new GameObject("ResumeButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            resumeGo.transform.SetParent(pausePanel.transform, false);
            RectTransform resumeRt = resumeGo.GetComponent<RectTransform>();
            resumeRt.anchorMin = new Vector2(0.5f, 0.5f);
            resumeRt.anchorMax = new Vector2(0.5f, 0.5f);
            resumeRt.sizeDelta = new Vector2(220f, 90f);
            resumeButtonImage = resumeGo.GetComponent<Image>();
            resumeButtonImage.color = Color.white;
            resumeButtonImage.preserveAspect = true;
            resumeButton = resumeGo.GetComponent<Button>();
            resumeButton.targetGraphic = resumeButtonImage;

            GameObject labelGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            labelGo.transform.SetParent(resumeGo.transform, false);
            TextMeshProUGUI label = labelGo.GetComponent<TextMeshProUGUI>();
            label.text = "Resume";
            label.fontSize = 28f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
            RectTransform labelRt = labelGo.GetComponent<RectTransform>();
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = Vector2.zero;
            labelRt.offsetMax = Vector2.zero;

            pausePanel.SetActive(false);
        }

        if (resumeButtonImage == null && resumeButton != null)
            resumeButtonImage = resumeButton.GetComponent<Image>();
        if (pausePanelImage == null && pausePanel != null)
            pausePanelImage = pausePanel.GetComponent<Image>();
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
        if (soundButton != null)
            soundButton.onClick.AddListener(OnSoundClicked);
        if (retryButton != null)
            retryButton.onClick.AddListener(OnRetryClicked);

        AudioSettingsManager audio = AudioSettingsManager.EnsureExists();
        if (musicSource != null)
            audio.SetMusicSource(musicSource);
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
        if (soundButton != null)
            soundButton.onClick.RemoveListener(OnSoundClicked);
        if (retryButton != null)
            retryButton.onClick.RemoveListener(OnRetryClicked);
        listenersBound = false;
    }

    private void OnPauseClicked()
    {
        GamePauseController.EnsureExists().Pause();
        if (pausePanel != null)
            pausePanel.SetActive(true);
        SyncControlVisuals();
    }

    private void OnResumeClicked()
    {
        if (pausePanel != null)
            pausePanel.SetActive(false);
        GamePauseController.EnsureExists().Resume();
        SyncControlVisuals();
    }

    private void OnSoundClicked()
    {
        AudioSettingsManager.EnsureExists().ToggleSfx();
        SyncControlVisuals();
    }

    private void OnRetryClicked()
    {
        if (pausePanel != null)
            pausePanel.SetActive(false);
        GamePauseController.EnsureExists().Resume();
        LevelDirector.EnsureExists().StartNewGame();
        SyncControlVisuals();
    }

    private void ApplyStaticSprites()
    {
        if (statusBarBackgroundImage != null && statusBarBackgroundSprite != null)
            statusBarBackgroundImage.sprite = statusBarBackgroundSprite;

        // Money background intentionally disabled — do not re-enable sprites here.

        if (pauseButtonImage != null && pauseButtonSprite != null)
            pauseButtonImage.sprite = pauseButtonSprite;

        if (resumeButtonImage != null && resumeButtonSprite != null)
            resumeButtonImage.sprite = resumeButtonSprite;

        if (retryButtonImage != null && retryButtonSprite != null)
            retryButtonImage.sprite = retryButtonSprite;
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

        ApplyToggleVisual(soundButtonImage, audio.SfxEnabled, soundOnSprite, soundOffSprite);
        ApplyLevelLabelLayout();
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
