using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Persistent pantry stock strip. Built under SafeArea (top-right) so it stays clear of
/// Active Orders (top-left) and StatusBar money text.
/// </summary>
public class InventoryStockHud : MonoBehaviour
{
    [SerializeField] private Vector2 anchoredPosition = new Vector2(-66f, -162f);
    [SerializeField] private Vector2 panelSize = new Vector2(510f, 85f);
    [SerializeField] private float iconSize = 36f;
    [SerializeField] private Color emptyTint = new Color(0.28f, 0.28f, 0.28f, 0.9f);

    [Header("Panel Visuals")]
    [Tooltip("Optional background sprite for InventoryStockSection. Leave empty until assigned.")]
    [SerializeField] private Sprite panelBackgroundSprite;

    private const float SlotSpacing = 6f;

    private RectTransform section;
    private RectTransform listRoot;
    private readonly List<Slot> slots = new List<Slot>();
    private bool built;
    private bool hooked;
    private bool sceneHooked;

    private struct Slot
    {
        public IngredientId Id;
        public Image Icon;
        public TextMeshProUGUI Qty;
        public Button Button;
    }

    private float nextRestockTime;
    private int lastRestockFrame = -1;

    private void Awake()
    {
        EnsureHudPersistence();
        EnsureLayout();
    }

    private void OnEnable()
    {
        Hook();
        HookScene();
        Refresh();
    }

    private void OnDisable()
    {
        Unhook();
    }

    private void OnDestroy()
    {
        UnhookScene();
        Unhook();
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
        built = false;
        section = null;
        listRoot = null;
        slots.Clear();
        EnsureLayout();
        Hook();
        Refresh();
    }

    private void Hook()
    {
        InventoryStock stock = InventoryStock.EnsureExists();
        if (hooked || stock == null)
            return;
        stock.Changed += Refresh;
        hooked = true;
    }

    private void Unhook()
    {
        if (!hooked)
            return;
        if (InventoryStock.Instance != null)
            InventoryStock.Instance.Changed -= Refresh;
        hooked = false;
    }

    private void EnsureHudPersistence()
    {
        Transform root = transform.root;
        if (root.GetComponent<HudPersistence>() == null)
            root.gameObject.AddComponent<HudPersistence>();
    }

    private void EnsureLayout()
    {
        // Migrate older serialized insets (right and top) without stacking offsets.
        if (anchoredPosition.x > -66f)
            anchoredPosition = new Vector2(-66f, anchoredPosition.y);
        if (anchoredPosition.y > -162f)
            anchoredPosition = new Vector2(anchoredPosition.x, -162f);

        if (built && section != null && listRoot != null)
        {
            section.anchoredPosition = anchoredPosition;
            return;
        }

        RectTransform safe = FindSafeParent();
        DestroyChildNamed(safe, "InventoryStockSection");

        section = CreatePanel(
            safe,
            "InventoryStockSection",
            new Vector2(1f, 1f),
            new Vector2(1f, 1f),
            new Vector2(1f, 1f),
            anchoredPosition,
            panelSize,
            new Color(0.06f, 0.1f, 0.16f, 0.88f));
        ApplyPanelBackground(section, panelBackgroundSprite);

        TextMeshProUGUI header = CreateLabel(section, "Header", "Stock", 16f);
        RectTransform headerRt = header.rectTransform;
        headerRt.anchorMin = new Vector2(0f, 1f);
        headerRt.anchorMax = new Vector2(1f, 1f);
        headerRt.pivot = new Vector2(0.5f, 1f);
        headerRt.anchoredPosition = new Vector2(0f, -4f);
        headerRt.sizeDelta = new Vector2(-12f, 20f);

        GameObject listGo = new GameObject("StockList", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter));
        listGo.transform.SetParent(section, false);
        listRoot = listGo.GetComponent<RectTransform>();
        listRoot.anchorMin = new Vector2(0f, 0f);
        listRoot.anchorMax = new Vector2(1f, 1f);
        listRoot.offsetMin = new Vector2(8f, 6f);
        listRoot.offsetMax = new Vector2(-8f, -24f);

        HorizontalLayoutGroup layout = listGo.GetComponent<HorizontalLayoutGroup>();
        layout.spacing = SlotSpacing;
        layout.childAlignment = TextAnchor.MiddleRight;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = listGo.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

        RebuildSlots();
        built = true;
    }

    private void RebuildSlots()
    {
        for (int i = listRoot.childCount - 1; i >= 0; i--)
            Destroy(listRoot.GetChild(i).gameObject);
        slots.Clear();

        InventoryStock stock = InventoryStock.EnsureExists();
        IReadOnlyList<IngredientData> ingredients = stock.GetCatalogIngredients();
        for (int i = 0; i < ingredients.Count; i++)
        {
            IngredientData data = ingredients[i];
            if (data == null)
                continue;
            // Stock HUD shows pantry ingredients only, not prepared products or removed sauces.
            if (data.Id == IngredientId.FrenchFries
                || data.Id == IngredientId.AssembledBurger
                || data.Id == IngredientId.Ketchup
                || data.Id == IngredientId.Mustard)
                continue;

            slots.Add(CreateSlot(data));
        }

        if (section != null)
            section.sizeDelta = panelSize;
    }

    private Slot CreateSlot(IngredientData data)
    {
        GameObject slotGo = new GameObject(data.Id + "Slot", typeof(RectTransform), typeof(LayoutElement), typeof(Image), typeof(Button));
        slotGo.transform.SetParent(listRoot, false);
        RectTransform slotRt = slotGo.GetComponent<RectTransform>();
        slotRt.sizeDelta = new Vector2(iconSize + 8f, iconSize + 18f);
        LayoutElement le = slotGo.GetComponent<LayoutElement>();
        le.preferredWidth = iconSize + 8f;
        le.preferredHeight = iconSize + 18f;
        Image slotBg = slotGo.GetComponent<Image>();
        slotBg.color = new Color(1f, 1f, 1f, 0.01f);
        slotBg.raycastTarget = true;
        Button button = slotGo.GetComponent<Button>();
        IngredientId id = data.Id;
        button.onClick.AddListener(() => RequestRestock(id));

        GameObject iconGo = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        iconGo.transform.SetParent(slotGo.transform, false);
        RectTransform iconRt = iconGo.GetComponent<RectTransform>();
        iconRt.anchorMin = new Vector2(0.5f, 1f);
        iconRt.anchorMax = new Vector2(0.5f, 1f);
        iconRt.pivot = new Vector2(0.5f, 1f);
        iconRt.anchoredPosition = new Vector2(0f, -2f);
        iconRt.sizeDelta = new Vector2(iconSize, iconSize);
        Image icon = iconGo.GetComponent<Image>();
        icon.sprite = data.Icon;
        icon.preserveAspect = true;
        icon.raycastTarget = false;

        GameObject qtyGo = new GameObject("Qty", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        qtyGo.transform.SetParent(slotGo.transform, false);
        RectTransform qtyRt = qtyGo.GetComponent<RectTransform>();
        qtyRt.anchorMin = new Vector2(0f, 0f);
        qtyRt.anchorMax = new Vector2(1f, 0f);
        qtyRt.pivot = new Vector2(0.5f, 0f);
        qtyRt.anchoredPosition = new Vector2(0f, 0f);
        qtyRt.sizeDelta = new Vector2(0f, 16f);
        TextMeshProUGUI qty = qtyGo.GetComponent<TextMeshProUGUI>();
        qty.fontSize = 14f;
        qty.alignment = TextAlignmentOptions.Center;
        qty.color = Color.white;
        qty.raycastTarget = false;
        qty.text = "0";

        return new Slot { Id = data.Id, Icon = icon, Qty = qty, Button = button };
    }

    private void RequestRestock(IngredientId id)
    {
        if (Time.frameCount == lastRestockFrame || Time.unscaledTime < nextRestockTime)
            return;
        lastRestockFrame = Time.frameCount;
        nextRestockTime = Time.unscaledTime + 0.2f;

        InventoryStock.RestockResult result = InventoryStock.EnsureExists().TryRestock(id);
        switch (result)
        {
            case InventoryStock.RestockResult.Restocked:
                IngredientData data = InventoryStock.EnsureExists().GetData(id);
                int cost = InventoryStock.EnsureExists().GetRestockCost(id);
                string name = data != null ? data.DisplayName : id.ToString();
                HudToast.Show("Restocked " + name + " (-$" + cost + ")");
                break;
            case InventoryStock.RestockResult.AlreadyFull:
                HudToast.Show("Storage full");
                break;
            case InventoryStock.RestockResult.CannotAfford:
                HudToast.Show("Not enough money");
                break;
            default:
                HudToast.Show("Cannot restock");
                break;
        }
    }

    private void Refresh()
    {
        EnsureLayout();
        if (slots.Count == 0)
            RebuildSlots();

        InventoryStock stock = InventoryStock.Instance != null
            ? InventoryStock.Instance
            : InventoryStock.EnsureExists();

        for (int i = 0; i < slots.Count; i++)
        {
            Slot slot = slots[i];
            int qty = stock.GetQuantity(slot.Id);
            if (slot.Qty != null)
                slot.Qty.text = qty.ToString();
            if (slot.Icon != null)
                slot.Icon.color = qty > 0 ? Color.white : emptyTint;
        }
    }

    private RectTransform FindSafeParent()
    {
        Transform safe = transform.Find("SafeArea");
        if (safe != null)
            return safe as RectTransform;

        SafeAreaFitter fitter = GetComponentInChildren<SafeAreaFitter>(true);
        if (fitter != null)
            return fitter.transform as RectTransform;

        return transform as RectTransform;
    }

    private static void DestroyChildNamed(Transform parent, string childName)
    {
        if (parent == null)
            return;
        Transform existing = parent.Find(childName);
        if (existing != null)
            DestroyImmediate(existing.gameObject);
    }

    private static void ApplyPanelBackground(RectTransform panel, Sprite sprite)
    {
        if (panel == null || sprite == null)
            return;
        Image image = panel.GetComponent<Image>();
        if (image == null)
            return;
        image.sprite = sprite;
        image.color = Color.white;
        image.type = Image.Type.Sliced;
        image.preserveAspect = false;
    }

    private static RectTransform CreatePanel(
        RectTransform parent,
        string name,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 pivot,
        Vector2 anchoredPos,
        Vector2 size,
        Color bg)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
        Image image = go.GetComponent<Image>();
        image.color = bg;
        image.raycastTarget = false;
        return rt;
    }

    private static TextMeshProUGUI CreateLabel(Transform parent, string name, string text, float size)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;
        return tmp;
    }
}
