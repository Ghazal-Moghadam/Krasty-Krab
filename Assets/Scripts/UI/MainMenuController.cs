using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Main Menu entry UI. Play requests a fresh campaign then fades into Restaurant.
/// Does not create GameSession or LevelDirector on the menu scene.
/// </summary>
public class MainMenuController : MonoBehaviour
{
    public const string RestaurantSceneName = "Restaurant";
    private const string KitchenSpriteSheetPath = "Assets/Sprites/Environment/Kitchen.png";
    private const string KitchenDecorSpriteName = "Kitchen_57";

    [SerializeField] private Sprite playButtonSprite;
    [SerializeField] private Sprite panelSprite;
    [SerializeField] private Sprite kitchenDecorSprite;

    private bool starting;
    private bool built;
    private Button playButton;
    private Button continueButton;
    private Button resultsButton;
    private TextMeshProUGUI titleLabel;
    private TextMeshProUGUI subtitleLabel;
    private TextMeshProUGUI playLabel;
    private TextMeshProUGUI continueLabel;
    private TextMeshProUGUI resultsLabel;
    private TextMeshProUGUI tipLabel;

    private void Awake()
    {
        EnsureEventSystem();
        EnsureCamera(); // AudioListener must exist before BGM Play.
        LocalizationManager.EnsureExists();
        AudioSettingsManager.EnsureExists();
        EnsureBuilt();
        RefreshEnglishUi();
    }

    private void OnEnable()
    {
        starting = false;
        if (playButton != null)
            playButton.interactable = true;
        RefreshEnglishUi();
        ApplyRecipePanelPositions();
        // Ensure BGM starts on MainMenu even when the manager already existed (return from gameplay).
        AudioSettingsManager.EnsureExists().RefreshForActiveScene(forceRestart: true);
    }

    /// <summary>Keeps recipe panel Y positions correct even if the menu was built earlier in the session.</summary>
    private void ApplyRecipePanelPositions()
    {
        Canvas canvas = GetComponentInChildren<Canvas>();
        if (canvas == null)
            return;

        Transform burger = canvas.transform.Find("BurgerRecipePanel");
        if (burger != null)
        {
            RectTransform rt = burger as RectTransform;
            if (rt != null)
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, -250f);
        }

        Transform fries = canvas.transform.Find("FriesRecipePanel");
        if (fries != null)
        {
            RectTransform rt = fries as RectTransform;
            if (rt != null)
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, 380f);
        }
    }

    private void RefreshEnglishUi()
    {
        LocalizationManager fonts = LocalizationManager.EnsureExists();
        fonts.ApplyFontToAllOpenUi();
        if (titleLabel != null)
            fonts.ApplyText(titleLabel, "Krusty Krab");
        if (subtitleLabel != null)
            fonts.ApplyText(subtitleLabel, "Restaurant Management");
        if (playLabel != null)
            fonts.ApplyText(playLabel, "New Game");
        if (continueLabel != null)
            fonts.ApplyText(continueLabel, "Continue");
        if (resultsLabel != null)
            fonts.ApplyText(resultsLabel, "Results");
        if (tipLabel != null)
            fonts.ApplyText(tipLabel, "Learn the recipes, then manage the grill.");
        if (continueButton != null)
            continueButton.interactable = GameSaveSystem.HasSaveFile() && GameSaveSystem.Current.HasCampaignProgress;
        RemoveLanguageControls();
    }

    private void RemoveLanguageControls()
    {
        Canvas canvas = GetComponentInChildren<Canvas>();
        if (canvas == null)
            return;

        Transform panel = canvas.transform.Find("Panel");
        if (panel == null)
            return;

        Transform lang = panel.Find("LanguageButton");
        if (lang != null)
            Destroy(lang.gameObject);
    }

    public void OnPlayClicked()
    {
        if (starting)
            return;

        starting = true;
        if (playButton != null)
            playButton.interactable = false;
        if (continueButton != null)
            continueButton.interactable = false;

        CampaignEntry.RequestStartNewGame();
        SceneFader.EnsureExists().FadeToScene(RestaurantSceneName, null);
    }

    public void OnContinueClicked()
    {
        if (starting)
            return;
        if (!GameSaveSystem.HasSaveFile() || !GameSaveSystem.Current.HasCampaignProgress)
            return;

        starting = true;
        if (playButton != null)
            playButton.interactable = false;
        if (continueButton != null)
            continueButton.interactable = false;

        CampaignEntry.RequestContinueFromSave();
        SceneFader.EnsureExists().FadeToScene(RestaurantSceneName, null);
    }

    public void OnResultsClicked()
    {
        LevelCompleteUI.EnsureExists().ShowHistoryFromSave();
    }

    private void EnsureBuilt()
    {
        if (built)
            return;

        Canvas canvas = GetComponentInChildren<Canvas>();
        if (canvas == null)
        {
            GameObject canvasGo = new GameObject(
                "MainMenuCanvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }

        Transform root = canvas.transform;

        Image backdrop = CreateStretchImage(root, "Backdrop");
        backdrop.color = new Color(0.05f, 0.28f, 0.42f, 1f);
        backdrop.raycastTarget = true;

        Image wash = CreateStretchImage(root, "Wash");
        wash.color = new Color(0.02f, 0.12f, 0.2f, 0.35f);
        wash.raycastTarget = false;

        EnsureKitchenDecor(root);

        Image panel = CreateCenteredImage(root, "Panel", new Vector2(560f, 420f), new Vector2(0f, 40f));
        panel.color = new Color(0.1f, 0.08f, 0.06f, 0.92f);
        if (panelSprite != null)
            panel.sprite = panelSprite;
        panel.raycastTarget = false;

        titleLabel = CreateLabel(
            panel.transform, "Title", "Krusty Krab", 64f, new Vector2(0f, 130f), new Vector2(500f, 80f));
        titleLabel.fontStyle = FontStyles.Bold;
        titleLabel.color = new Color(1f, 0.85f, 0.25f, 1f);

        subtitleLabel = CreateLabel(
            panel.transform, "Subtitle", "Restaurant Management", 32f, new Vector2(0f, 78f), new Vector2(480f, 36f));
        subtitleLabel.color = new Color(0.85f, 0.92f, 0.95f, 0.95f);

        GameObject playGo = new GameObject(
            "PlayButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        playGo.transform.SetParent(panel.transform, false);
        RectTransform playRt = playGo.GetComponent<RectTransform>();
        playRt.anchorMin = new Vector2(0.5f, 0.5f);
        playRt.anchorMax = new Vector2(0.5f, 0.5f);
        playRt.pivot = new Vector2(0.5f, 0.5f);
        playRt.anchoredPosition = new Vector2(0f, 20f);
        playRt.sizeDelta = new Vector2(240f, 64f);

        Image playImage = playGo.GetComponent<Image>();
        if (playButtonSprite != null)
        {
            playImage.sprite = playButtonSprite;
            playImage.color = Color.white;
        }
        else
        {
            playImage.color = new Color(0.85f, 0.55f, 0.12f, 1f);
        }

        playButton = playGo.GetComponent<Button>();
        playButton.targetGraphic = playImage;
        playButton.onClick.AddListener(OnPlayClicked);

        playLabel = CreateLabel(
            playGo.transform, "PlayLabel", "New Game", 32f, Vector2.zero, new Vector2(200f, 48f));
        playLabel.fontStyle = FontStyles.Bold;

        GameObject contGo = new GameObject(
            "ContinueButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        contGo.transform.SetParent(panel.transform, false);
        RectTransform contRt = contGo.GetComponent<RectTransform>();
        contRt.anchorMin = new Vector2(0.5f, 0.5f);
        contRt.anchorMax = new Vector2(0.5f, 0.5f);
        contRt.anchoredPosition = new Vector2(0f, -50f);
        contRt.sizeDelta = new Vector2(240f, 52f);
        Image contImg = contGo.GetComponent<Image>();
        contImg.color = new Color(0.25f, 0.55f, 0.45f, 1f);
        continueButton = contGo.GetComponent<Button>();
        continueButton.targetGraphic = contImg;
        continueButton.onClick.AddListener(OnContinueClicked);
        continueLabel = CreateLabel(contGo.transform, "ContinueLabel", "Continue", 26f, Vector2.zero, new Vector2(200f, 40f));

        GameObject resultsGo = new GameObject(
            "ResultsButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        resultsGo.transform.SetParent(panel.transform, false);
        RectTransform resultsRt = resultsGo.GetComponent<RectTransform>();
        resultsRt.anchorMin = new Vector2(0.5f, 0.5f);
        resultsRt.anchorMax = new Vector2(0.5f, 0.5f);
        resultsRt.anchoredPosition = new Vector2(0f, -110f);
        resultsRt.sizeDelta = new Vector2(240f, 48f);
        Image resultsImg = resultsGo.GetComponent<Image>();
        resultsImg.color = new Color(0.35f, 0.4f, 0.5f, 1f);
        resultsButton = resultsGo.GetComponent<Button>();
        resultsButton.targetGraphic = resultsImg;
        resultsButton.onClick.AddListener(OnResultsClicked);
        resultsLabel = CreateLabel(resultsGo.transform, "ResultsLabel", "Results", 24f, Vector2.zero, new Vector2(200f, 36f));

        tipLabel = CreateLabel(
            panel.transform,
            "Tip",
            "Learn the recipes, then manage the grill.",
            22f,
            new Vector2(0f, -165f),
            new Vector2(480f, 36f));
        tipLabel.color = new Color(0.75f, 0.8f, 0.85f, 0.85f);

        BuildRecipeGuides(root);

        built = true;
        LocalizationManager.EnsureExists().ApplyFontToAllOpenUi();
    }

    private void EnsureKitchenDecor(Transform root)
    {
        Sprite decor = kitchenDecorSprite;
        if (decor == null)
            decor = LoadKitchen57Sprite();
        if (decor == null)
            return;

        kitchenDecorSprite = decor;

        Image image = CreateCenteredImage(root, "KitchenDecor", new Vector2(520f, 1020f), new Vector2(270f, -40f));
        image.sprite = decor;
        image.preserveAspect = true;
        image.color = new Color(1f, 1f, 1f, 0.18f);
        image.raycastTarget = false;
        image.transform.SetSiblingIndex(2);
        image.transform.localScale = Vector3.one;
    }

    private void BuildRecipeGuides(Transform root)
    {
        InventoryCatalog catalog = Resources.Load<InventoryCatalog>("InventoryCatalog");
        FoodItemData coralFries = Resources.Load<FoodItemData>("Menu/CoralFries");
        if (coralFries == null)
            coralFries = LoadFoodAsset("Assets/Data/Food/CoralFries.asset");

        RectTransform burgerPanel = CreateRecipePanel(
            root, "BurgerRecipePanel", new Vector2(-360f, -250f), new Vector2(520f, 220f), Vector3.one);

        RecipeStep[] burgerSteps =
        {
            MakeIngredientStep(catalog, IngredientId.BurgerBun, IngredientState.Raw, "Bread"),
            MakeIngredientStep(catalog, IngredientId.BurgerPatty, IngredientState.Cooked, "Patty"),
            MakeIngredientStep(catalog, IngredientId.Tomato, IngredientState.Chopped, "Tomato"),
            MakeIngredientStep(catalog, IngredientId.Cheese, IngredientState.Raw, "Cheese"),
            MakeIngredientStep(catalog, IngredientId.Lettuce, IngredientState.Chopped, "Lettuce"),
            MakeIngredientStep(catalog, IngredientId.Plate, IngredientState.Raw, "Plate"),
        };
        BuildRecipeRow(burgerPanel, "BurgerRow", burgerSteps, new Vector2(0f, -10f), -40f);

        RectTransform friesPanel = CreateRecipePanel(
            root,
            "FriesRecipePanel",
            new Vector2(-360f, 380f),
            new Vector2(520f, 200f),
            new Vector3(0.87f, 0.87f, 0.87f));

        RecipeStep[] friesSteps =
        {
            // Unwashed potato uses Raw + dirt tint in IngredientData (Dirty enum is for plates).
            MakeIngredientStep(catalog, IngredientId.Potato, IngredientState.Raw, "Dirty"),
            MakeIngredientStep(catalog, IngredientId.Potato, IngredientState.Washed, "Washed"),
            MakeIngredientStep(catalog, IngredientId.Potato, IngredientState.Chopped, "Chopped"),
            MakeIngredientStep(catalog, IngredientId.FrenchFries, IngredientState.Cooked, "Fried"),
            MakeFoodStep(coralFries, catalog != null ? catalog.Get(IngredientId.FrenchFries) : null, "Served"),
        };
        BuildRecipeRow(friesPanel, "FriesRow", friesSteps, new Vector2(0f, -14f), 4f);
    }

    private static RecipeStep MakeIngredientStep(
        InventoryCatalog catalog, IngredientId id, IngredientState state, string label)
    {
        IngredientData data = catalog != null ? catalog.Get(id) : null;
        if (data == null)
            data = LoadIngredientAsset(id);

        Sprite icon = data != null ? data.GetIcon(state) : null;
        Color tint = data != null ? data.GetIconTint(state) : Color.white;
        return new RecipeStep(label, icon, tint);
    }

    private static RecipeStep MakeFoodStep(FoodItemData food, IngredientData friesFallback, string label)
    {
        Sprite icon = food != null ? food.Icon : null;
        if (icon == null && friesFallback != null)
            icon = friesFallback.GetIcon(IngredientState.Cooked);
        return new RecipeStep(label, icon, Color.white);
    }

    private static RectTransform CreateRecipePanel(
        Transform root, string name, Vector2 pos, Vector2 size, Vector3 scale)
    {
        // No panel background Image — transparent recipe container only.
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(root, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition3D = new Vector3(pos.x, pos.y, 0f);
        rt.sizeDelta = size;
        rt.localScale = scale;
        return rt;
    }

    private static void BuildRecipeRow(
        Transform parent, string name, RecipeStep[] steps, Vector2 pos, float spacing)
    {
        GameObject row = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup));
        row.transform.SetParent(parent, false);
        RectTransform rowRt = row.GetComponent<RectTransform>();
        rowRt.anchorMin = new Vector2(0.5f, 0.5f);
        rowRt.anchorMax = new Vector2(0.5f, 0.5f);
        rowRt.pivot = new Vector2(0.5f, 0.5f);
        rowRt.anchoredPosition = pos;
        rowRt.sizeDelta = new Vector2(500f, 120f);

        HorizontalLayoutGroup layout = row.GetComponent<HorizontalLayoutGroup>();
        layout.spacing = spacing;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        for (int i = 0; i < steps.Length; i++)
        {
            CreateRecipeStepCell(row.transform, steps[i], i < steps.Length - 1);
        }
    }

    private static void CreateRecipeStepCell(Transform parent, RecipeStep step, bool addArrow)
    {
        GameObject cell = new GameObject("Step_" + step.Label, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
        cell.transform.SetParent(parent, false);
        LayoutElement le = cell.GetComponent<LayoutElement>();
        le.preferredWidth = 72f;
        le.preferredHeight = 110f;

        VerticalLayoutGroup v = cell.GetComponent<VerticalLayoutGroup>();
        v.spacing = 2f;
        v.childAlignment = TextAnchor.UpperCenter;
        v.childControlWidth = true;
        v.childControlHeight = false;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;

        GameObject iconGo = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement));
        iconGo.transform.SetParent(cell.transform, false);
        LayoutElement iconLe = iconGo.GetComponent<LayoutElement>();
        iconLe.preferredWidth = 56f;
        iconLe.preferredHeight = 56f;
        Image iconImage = iconGo.GetComponent<Image>();
        iconImage.preserveAspect = true;
        iconImage.raycastTarget = false;
        if (step.Icon != null)
        {
            iconImage.sprite = step.Icon;
            iconImage.color = step.Tint.a > 0.01f ? step.Tint : Color.white;
        }
        else
        {
            iconImage.color = new Color(0.35f, 0.4f, 0.45f, 0.9f);
        }

        GameObject labelGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI), typeof(LayoutElement));
        labelGo.transform.SetParent(cell.transform, false);
        LayoutElement labelLe = labelGo.GetComponent<LayoutElement>();
        labelLe.preferredHeight = 38f;
        TextMeshProUGUI label = labelGo.GetComponent<TextMeshProUGUI>();
        label.text = step.Label;
        label.fontSize = 24f;
        label.alignment = TextAlignmentOptions.Center;
        label.color = new Color(0.9f, 0.93f, 0.95f, 1f);
        label.raycastTarget = false;

        if (!addArrow)
            return;

        GameObject arrowGo = new GameObject("Arrow", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI), typeof(LayoutElement));
        arrowGo.transform.SetParent(parent, false);
        LayoutElement arrowLe = arrowGo.GetComponent<LayoutElement>();
        arrowLe.preferredWidth = 18f;
        arrowLe.preferredHeight = 56f;
        TextMeshProUGUI arrow = arrowGo.GetComponent<TextMeshProUGUI>();
        arrow.text = ">";
        arrow.fontSize = 38f;
        arrow.fontStyle = FontStyles.Bold;
        arrow.alignment = TextAlignmentOptions.Center;
        arrow.color = new Color(1f, 0.85f, 0.35f, 0.95f);
        arrow.raycastTarget = false;
    }

    private static Sprite LoadKitchen57Sprite()
    {
#if UNITY_EDITOR
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(KitchenSpriteSheetPath);
        if (assets == null)
            return null;

        for (int i = 0; i < assets.Length; i++)
        {
            Sprite sprite = assets[i] as Sprite;
            if (sprite != null && sprite.name == KitchenDecorSpriteName)
                return sprite;
        }
#endif
        return null;
    }

    private static IngredientData LoadIngredientAsset(IngredientId id)
    {
#if UNITY_EDITOR
        string path = "Assets/Data/Ingredients/" + id + ".asset";
        if (id == IngredientId.AssembledBurger)
            path = "Assets/Data/Ingredients/AssembledBurger.asset";
        return AssetDatabase.LoadAssetAtPath<IngredientData>(path);
#else
        return null;
#endif
    }

    private static FoodItemData LoadFoodAsset(string path)
    {
#if UNITY_EDITOR
        return AssetDatabase.LoadAssetAtPath<FoodItemData>(path);
#else
        return null;
#endif
    }

    private static Image CreateStretchImage(Transform parent, string name)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return go.GetComponent<Image>();
    }

    private static Image CreateCenteredImage(Transform parent, string name, Vector2 size, Vector2 pos)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return go.GetComponent<Image>();
    }

    private static TextMeshProUGUI CreateLabel(
        Transform parent, string name, string text, float size, Vector2 pos, Vector2 dim)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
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

    private static void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>() != null)
            return;

        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
    }

    private static void EnsureCamera()
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.04f, 0.2f, 0.32f, 1f);
            cam.orthographic = true;
        }

        // MainMenu scene camera historically lacked an AudioListener — without it BGM is silent.
        if (cam.GetComponent<AudioListener>() == null)
            cam.gameObject.AddComponent<AudioListener>();
    }

    private readonly struct RecipeStep
    {
        public readonly string Label;
        public readonly Sprite Icon;
        public readonly Color Tint;

        public RecipeStep(string label, Sprite icon, Color tint)
        {
            Label = label;
            Icon = icon;
            Tint = tint;
        }
    }
}
