using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Persistent unified order HUD:
/// - Active Orders: top-left food icons × quantities
/// - Waiting for Order: bottom-left customer count only
/// Survives Restaurant/Kitchen loads via HudPersistence / DontDestroyOnLoad.
/// </summary>
public class OrderUI : MonoBehaviour
{
    [SerializeField] private OrderManager orderManager;

    [Header("Active Orders Section")]
    [Tooltip("Background sprite for ActiveOrdersSection (Hud_25).")]
    [SerializeField] private Sprite activeOrdersBackgroundSprite;
    [SerializeField] private Vector2 activeOrdersAnchoredPosition = new Vector2(30f, -250f);
    [SerializeField] private Vector2 activeOrdersSize = new Vector2(300f, 280f);

    private static readonly Vector2 MinActiveOrdersSize = new Vector2(300f, 280f);

    [Header("Waiting Count Section")]
    [Tooltip("Optional background sprite for WaitingCountSection. Leave empty until assigned.")]
    [SerializeField] private Sprite waitingCountBackgroundSprite;
    [SerializeField] private Vector2 waitingCountAnchoredPosition = new Vector2(16f, 16f);
    [SerializeField] private Vector2 waitingCountSize = new Vector2(260f, 48f);

    [Header("Legacy refs (optional)")]
    [SerializeField] private GameObject panel;
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI statusText;
    [SerializeField] private RectTransform itemListRoot;
    [SerializeField] private GameObject orderLinePrefab;
    [SerializeField] private RectTransform menuBoardRoot;
    [SerializeField] private GameObject menuItemPrefab;

    private RectTransform waitingSection;
    private RectTransform activeSection;
    private TextMeshProUGUI waitingHeader;
    private TextMeshProUGUI activeHeader;
    private RectTransform activeList;
    private readonly List<GameObject> spawnedRows = new List<GameObject>();
    private bool built;
    private bool eventsHooked;
    private bool sceneHooked;

    public CustomerOrder ShownOrder { get; private set; }

    private void Awake()
    {
        EnsureHudPersistence();
        EnsureLayout();
        SetPanelVisible(true);
        HideLegacyNoise();
    }

    private void OnEnable()
    {
        // Scene-local duplicate canvases are destroyed by HudPersistence; never subscribe them.
        if (HudPersistence.Instance != null && !HudPersistence.IsDontDestroyOnLoad(gameObject))
            return;

        HookEvents();
        HookScene();
        Rebuild();
    }

    private void OnDisable()
    {
        UnhookEvents();
    }

    private void OnDestroy()
    {
        // Duplicate Restaurant canvases can re-subscribe via sceneLoaded after OnDisable;
        // always clear both hooks here so destroyed instances never stay in the event lists.
        UnhookScene();
        UnhookEvents();
    }

    private void Update()
    {
        if (Time.frameCount % 20 != 0)
            return;

        // Persistent HUD must not rebuild on Main Menu / while tear-down is mid-flight.
        if (!isActiveAndEnabled)
            return;
        string sceneName = SceneManager.GetActiveScene().name;
        if (sceneName == "MainMenu")
            return;
        if (this == null || panel == null)
            return;

        Rebuild();
    }

    /// <summary>
    /// Called after scene loads so the persistent HUD rebinds and stays visible.
    /// </summary>
    public void HandleSceneReloaded()
    {
        if (orderManager == null)
            orderManager = OrderManager.Instance;

        UnhookEvents();
        HookEvents();
        built = false;
        waitingSection = null;
        activeSection = null;
        activeList = null;
        ForceRebuildLayout();
        SetPanelVisible(true);
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);
        Rebuild();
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
        // Only the persistent HUD should rebuild. Scene-local duplicates are destroyed by
        // HudPersistence and must not re-hook CustomerManager while dying.
        // Unity fake-null check first — accessing isActiveAndEnabled on a destroyed
        // OrderUI throws MissingReferenceException during Main Menu tear-down.
        if (this == null)
            return;
        if (!isActiveAndEnabled || !HudPersistence.IsDontDestroyOnLoad(gameObject))
            return;

        HandleSceneReloaded();
    }

    private void HookEvents()
    {
        if (eventsHooked)
            return;

        if (orderManager == null)
            orderManager = OrderManager.Instance;

        CustomerManager customers = CustomerManager.EnsureExists();
        customers.RecordsChanged += HandleChanged;

        if (orderManager != null)
            orderManager.OrdersChanged += HandleChanged;

        eventsHooked = true;
    }

    private void UnhookEvents()
    {
        if (!eventsHooked)
            return;

        if (CustomerManager.Instance != null)
            CustomerManager.Instance.RecordsChanged -= HandleChanged;

        if (orderManager != null)
            orderManager.OrdersChanged -= HandleChanged;

        eventsHooked = false;
    }

    private void HandleChanged()
    {
        Rebuild();
    }

    private void EnsureHudPersistence()
    {
        Transform root = transform.root;
        if (root.GetComponent<HudPersistence>() == null)
            root.gameObject.AddComponent<HudPersistence>();
    }

    private void HideLegacyNoise()
    {
        if (titleText != null)
            titleText.gameObject.SetActive(false);
        if (statusText != null)
            statusText.gameObject.SetActive(false);
        if (itemListRoot != null)
            itemListRoot.gameObject.SetActive(false);
        if (menuBoardRoot != null)
        {
            Transform board = menuBoardRoot.parent;
            if (board != null)
                board.gameObject.SetActive(false);
            else
                menuBoardRoot.gameObject.SetActive(false);
        }
    }

    private void EnsureLayout()
    {
        if (built && panel != null && waitingSection != null && activeSection != null
            && waitingHeader != null && activeList != null)
        {
            ApplyActiveOrdersChrome();
            return;
        }

        ForceRebuildLayout();
    }

    private Vector2 ResolvedActiveOrdersSize()
    {
        Vector2 size = activeOrdersSize;
        if (size.y < MinActiveOrdersSize.y)
            size.y = MinActiveOrdersSize.y;
        if (size.x < MinActiveOrdersSize.x)
            size.x = MinActiveOrdersSize.x;
        return size;
    }

    private void ApplyActiveOrdersChrome()
    {
        if (activeSection == null)
            return;

        // Keep approved mobile inset; migrate older serialized X without touching Y.
        if (!Mathf.Approximately(activeOrdersAnchoredPosition.x, 30f))
            activeOrdersAnchoredPosition = new Vector2(30f, activeOrdersAnchoredPosition.y);

        activeSection.sizeDelta = ResolvedActiveOrdersSize();
        activeSection.anchoredPosition = activeOrdersAnchoredPosition;
        ApplyActiveHeaderLayout(activeHeader != null ? activeHeader.rectTransform : null);
        ApplyActiveListScrollLayout(activeList != null ? activeList.parent as RectTransform : null);
    }

    private void ForceRebuildLayout()
    {
        HideLegacyNoise();

        if (panel == null)
        {
            Transform existing = transform.Find("OrderPanel");
            if (existing != null)
                panel = existing.gameObject;
            if (panel == null)
            {
                Transform safe = FindSafeParent();
                Transform underSafe = safe.Find("OrderPanel");
                if (underSafe != null)
                    panel = underSafe.gameObject;
            }
        }

        if (panel == null)
        {
            GameObject panelGo = new GameObject("OrderPanel", typeof(RectTransform));
            panelGo.transform.SetParent(FindSafeParent(), false);
            panel = panelGo;
        }

        for (int i = panel.transform.childCount - 1; i >= 0; i--)
            DestroyImmediate(panel.transform.GetChild(i).gameObject);

        // Hide legacy OrderPanel host — corner sections parent directly to SafeArea so
        // top/bottom anchors are not distorted by a collapsed intermediate rect.
        RectTransform panelRt = panel.GetComponent<RectTransform>();
        panelRt.anchorMin = new Vector2(0.5f, 0.5f);
        panelRt.anchorMax = new Vector2(0.5f, 0.5f);
        panelRt.pivot = new Vector2(0.5f, 0.5f);
        panelRt.anchoredPosition = Vector2.zero;
        panelRt.sizeDelta = Vector2.zero;
        panel.SetActive(false);

        Image bg = panel.GetComponent<Image>();
        if (bg != null)
        {
            bg.color = Color.clear;
            bg.raycastTarget = false;
        }

        VerticalLayoutGroup staleLayout = panel.GetComponent<VerticalLayoutGroup>();
        if (staleLayout != null)
            DestroyImmediate(staleLayout);

        RectTransform safeRt = FindSafeParent() as RectTransform;
        if (safeRt == null)
            safeRt = transform as RectTransform;

        // Remove any previous corner sections under SafeArea from earlier rebuilds.
        DestroyChildNamed(safeRt, "ActiveOrdersSection");
        DestroyChildNamed(safeRt, "WaitingCountSection");

        // Active Orders — top-left (below StatusBar money/happy strip).
        activeSection = CreateCornerPanel(
            safeRt,
            "ActiveOrdersSection",
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            activeOrdersAnchoredPosition,
            ResolvedActiveOrdersSize(),
            new Color(0.05f, 0.14f, 0.07f, 0.88f),
            activeOrdersBackgroundSprite);

        activeHeader = CreateHeader(activeSection, "ActiveHeader", "Active Orders");
        activeHeader.alignment = TextAlignmentOptions.Left;
        activeList = CreateIconList(activeSection, "ActiveList");
        ApplyActiveOrdersChrome();

        // Waiting for Order — bottom-left count only.
        waitingSection = CreateCornerPanel(
            safeRt,
            "WaitingCountSection",
            new Vector2(0f, 0f),
            new Vector2(0f, 0f),
            new Vector2(0f, 0f),
            waitingCountAnchoredPosition,
            waitingCountSize,
            new Color(0.26f, 0.14f, 0.05f, 0.88f),
            waitingCountBackgroundSprite);

        waitingHeader = CreateHeader(waitingSection, "WaitingCount", "0 Customers Waiting");
        waitingHeader.fontSize = 18f;
        waitingHeader.alignment = TextAlignmentOptions.MidlineLeft;
        RectTransform waitingHeaderRt = waitingHeader.rectTransform;
        waitingHeaderRt.anchorMin = Vector2.zero;
        waitingHeaderRt.anchorMax = Vector2.one;
        waitingHeaderRt.pivot = new Vector2(0.5f, 0.5f);
        waitingHeaderRt.offsetMin = new Vector2(14f, 6f);
        waitingHeaderRt.offsetMax = new Vector2(-14f, -6f);
        waitingHeaderRt.sizeDelta = Vector2.zero;

        built = true;
    }

    private Transform FindSafeParent()
    {
        Transform safe = transform.Find("SafeArea");
        if (safe != null)
            return safe;
        SafeAreaFitter fitter = GetComponentInChildren<SafeAreaFitter>(true);
        if (fitter != null)
            return fitter.transform;
        return transform;
    }

    private static void DestroyChildNamed(Transform parent, string childName)
    {
        if (parent == null)
            return;
        Transform existing = parent.Find(childName);
        if (existing != null)
            DestroyImmediate(existing.gameObject);
    }

    private static RectTransform CreateCornerPanel(
        RectTransform parent,
        string name,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 pivot,
        Vector2 anchoredPosition,
        Vector2 sizeDelta,
        Color tint,
        Sprite backgroundSprite)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPosition;
        rt.sizeDelta = sizeDelta;
        Image img = go.GetComponent<Image>();
        img.raycastTarget = false;
        if (backgroundSprite != null)
        {
            img.sprite = backgroundSprite;
            img.color = Color.white;
            img.type = Image.Type.Sliced;
            img.preserveAspect = false;
        }
        else
        {
            img.sprite = null;
            img.color = tint;
        }
        return rt;
    }

    private static void ApplyActiveHeaderLayout(RectTransform rt)
    {
        if (rt == null)
            return;

        // Left 80, Right -27, Pos Y -79, Height 28 (stretch X, top-anchored Y).
        const float left = 80f;
        const float right = -27f;
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition3D = new Vector3((left - right) * 0.5f, -79f, 0f);
        rt.sizeDelta = new Vector2(-(left + right), 28f);
    }

    private static void ApplyActiveListScrollLayout(RectTransform scrollRt)
    {
        if (scrollRt == null)
            return;

        // Fill the panel below the header so the viewport (not only content) is tall.
        const float left = 12f;
        const float right = 12f;
        const float bottom = 10f;
        const float top = 100f; // leave room for ActiveHeader at Pos Y -79
        scrollRt.anchorMin = Vector2.zero;
        scrollRt.anchorMax = Vector2.one;
        scrollRt.pivot = new Vector2(0.5f, 0.5f);
        scrollRt.offsetMin = new Vector2(left, bottom);
        scrollRt.offsetMax = new Vector2(-right, -top);
        scrollRt.sizeDelta = Vector2.zero;
    }

    private static TextMeshProUGUI CreateHeader(RectTransform parent, string name, string text)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -6f);
        rt.sizeDelta = new Vector2(-20f, 28f);
        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = 17f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = new Color(1f, 0.94f, 0.78f, 1f);
        tmp.alignment = TextAlignmentOptions.Left;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static RectTransform CreateIconList(RectTransform parent, string name)
    {
        GameObject scrollGo = new GameObject(name + "Scroll", typeof(RectTransform), typeof(Image), typeof(ScrollRect), typeof(RectMask2D));
        scrollGo.transform.SetParent(parent, false);
        RectTransform scrollRt = scrollGo.GetComponent<RectTransform>();
        scrollRt.anchorMin = Vector2.zero;
        scrollRt.anchorMax = Vector2.one;
        scrollRt.offsetMin = new Vector2(8f, 8f);
        scrollRt.offsetMax = new Vector2(-8f, -36f);
        Image scrollBg = scrollGo.GetComponent<Image>();
        scrollBg.color = new Color(0f, 0f, 0f, 0.1f);
        scrollBg.raycastTarget = true;

        GameObject content = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        content.transform.SetParent(scrollGo.transform, false);
        RectTransform contentRt = content.GetComponent<RectTransform>();
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = new Vector2(0f, 0f);

        VerticalLayoutGroup v = content.GetComponent<VerticalLayoutGroup>();
        v.spacing = 6f;
        v.padding = new RectOffset(4, 4, 2, 2);
        v.childAlignment = TextAnchor.UpperLeft;
        v.childControlHeight = true;
        v.childControlWidth = true;
        v.childForceExpandHeight = false;
        v.childForceExpandWidth = true;

        ContentSizeFitter fitter = content.GetComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

        ScrollRect scroll = scrollGo.GetComponent<ScrollRect>();
        scroll.content = contentRt;
        scroll.viewport = scrollRt;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        return contentRt;
    }

    private void Rebuild()
    {
        EnsureLayout();
        ClearRows();

        CustomerManager manager = CustomerManager.EnsureExists();
        List<CustomerRuntimeRecord> waiting = manager.GetWaitingForRegistration();
        List<CustomerRuntimeRecord> active = manager.GetActiveWaitingOrders();

        LocalizationManager fonts = LocalizationManager.EnsureExists();
        if (waitingHeader != null)
        {
            int count = waiting.Count;
            fonts.ApplyText(waitingHeader, count == 1
                ? "1 Customer Waiting"
                : count + " Customers Waiting");
        }

        if (activeHeader != null)
            fonts.ApplyText(activeHeader, "Active Orders");

        SpawnAggregatedActiveFoodRows(active);

        ShownOrder = null;
        if (orderManager != null && active.Count > 0)
            ShownOrder = orderManager.GetOrderForCustomerId(active[0].CustomerId);
    }

    private void SpawnAggregatedActiveFoodRows(List<CustomerRuntimeRecord> active)
    {
        if (activeList == null)
            return;

        // Aggregate identical food items so the top-left HUD stays compact.
        Dictionary<string, AggregatedFood> totals = new Dictionary<string, AggregatedFood>();
        List<string> orderKeys = new List<string>();

        for (int i = 0; i < active.Count; i++)
        {
            CustomerRuntimeRecord record = active[i];
            if (record == null || record.OrderLines == null)
                continue;

            for (int lineIndex = 0; lineIndex < record.OrderLines.Count; lineIndex++)
            {
                OrderLineSnapshot snap = record.OrderLines[lineIndex];
                if (snap == null || string.IsNullOrEmpty(snap.ItemId) || snap.Quantity <= 0)
                    continue;

                int remaining = snap.Quantity - snap.DeliveredQuantity;
                if (remaining <= 0)
                    continue;

                FoodItemData item = null;
                if (orderManager != null && orderManager.Menu != null)
                    item = orderManager.Menu.GetItemById(snap.ItemId);

                if (!totals.TryGetValue(snap.ItemId, out AggregatedFood agg))
                {
                    agg = new AggregatedFood
                    {
                        ItemId = snap.ItemId,
                        Quantity = 0,
                        Icon = item != null ? item.Icon : null,
                        DisplayName = item != null ? item.DisplayName : snap.ItemId
                    };
                    totals[snap.ItemId] = agg;
                    orderKeys.Add(snap.ItemId);
                }

                agg.Quantity += remaining;
                if (agg.Icon == null && item != null)
                    agg.Icon = item.Icon;
            }
        }

        for (int i = 0; i < orderKeys.Count; i++)
        {
            AggregatedFood food = totals[orderKeys[i]];
            SpawnFoodRow(food);
        }
    }

    private void SpawnFoodRow(AggregatedFood food)
    {
        GameObject row = new GameObject("FoodRow", typeof(RectTransform), typeof(Image), typeof(LayoutElement), typeof(HorizontalLayoutGroup));
        row.transform.SetParent(activeList, false);
        Image bg = row.GetComponent<Image>();
        bg.color = new Color(0.08f, 0.18f, 0.1f, 0.9f);
        bg.raycastTarget = false;

        LayoutElement le = row.GetComponent<LayoutElement>();
        le.preferredHeight = 44f;
        le.minHeight = 44f;
        le.flexibleWidth = 1f;

        HorizontalLayoutGroup h = row.GetComponent<HorizontalLayoutGroup>();
        h.padding = new RectOffset(8, 8, 4, 4);
        h.spacing = 10f;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = false;
        h.childControlHeight = false;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = false;

        GameObject iconGo = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement));
        iconGo.transform.SetParent(row.transform, false);
        RectTransform irt = iconGo.GetComponent<RectTransform>();
        irt.sizeDelta = new Vector2(34f, 34f);
        LayoutElement ile = iconGo.GetComponent<LayoutElement>();
        ile.preferredWidth = 34f;
        ile.preferredHeight = 34f;
        Image icon = iconGo.GetComponent<Image>();
        icon.sprite = food.Icon;
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        icon.color = food.Icon != null ? Color.white : new Color(1f, 1f, 1f, 0.25f);

        GameObject qtyGo = new GameObject("Qty", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI), typeof(LayoutElement));
        qtyGo.transform.SetParent(row.transform, false);
        LayoutElement qle = qtyGo.GetComponent<LayoutElement>();
        qle.preferredWidth = 180f;
        qle.flexibleWidth = 1f;
        qle.preferredHeight = 34f;
        TextMeshProUGUI qty = qtyGo.GetComponent<TextMeshProUGUI>();
        qty.text = "×" + food.Quantity;
        qty.fontSize = 20f;
        qty.fontStyle = FontStyles.Bold;
        qty.color = Color.white;
        qty.alignment = TextAlignmentOptions.MidlineLeft;
        qty.raycastTarget = false;

        spawnedRows.Add(row);
    }

    private void ClearRows()
    {
        for (int i = 0; i < spawnedRows.Count; i++)
        {
            if (spawnedRows[i] != null)
                Destroy(spawnedRows[i]);
        }
        spawnedRows.Clear();
    }

    private void SetPanelVisible(bool visible)
    {
        if (activeSection != null && activeSection.gameObject.activeSelf != visible)
            activeSection.gameObject.SetActive(visible);
        if (waitingSection != null && waitingSection.gameObject.activeSelf != visible)
            waitingSection.gameObject.SetActive(visible);
    }

    private sealed class AggregatedFood
    {
        public string ItemId;
        public string DisplayName;
        public Sprite Icon;
        public int Quantity;
    }
}

/// <summary>Shared white sprite so UI Filled images actually render.</summary>
public static class UiWhiteSprite
{
    private static Sprite sprite;

    public static Sprite Sprite
    {
        get
        {
            if (sprite != null)
                return sprite;

            Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[16];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = Color.white;
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            sprite = Sprite.Create(tex, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 4f);
            sprite.name = "UiWhiteSprite";
            return sprite;
        }
    }
}
